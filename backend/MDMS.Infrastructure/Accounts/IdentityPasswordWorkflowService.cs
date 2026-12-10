using System.Security.Cryptography;
using System.Text;
using MDMS.Application.Accounts;
using MDMS.Application.Email;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Email;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Accounts;

public sealed class IdentityPasswordWorkflowService(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext dbContext,
    IEmailSender emailSender,
    IConfiguration configuration,
    ILogger<IdentityPasswordWorkflowService> logger,
    TimeProvider? clock = null) : IPasswordWorkflowService
{
    private const int ResetTokenExpiryMinutes = 30;
    private TimeProvider Clock => clock ?? TimeProvider.System;

    public async Task RequestPasswordResetAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(email))
            return;

        var normalizedEmail = User.NormalizeEmail(email);
        var identityUser = await userManager.FindByEmailAsync(email.Trim());
        var domainUser = await dbContext.DomainUsers
            .SingleOrDefaultAsync(candidate => candidate.Email == normalizedEmail, cancellationToken);

        if (domainUser is null || !domainUser.IsActive)
            return;

        if (identityUser is not null && !identityUser.IsActive)
            return;

        var recipientEmail = domainUser.Email;
        if (string.IsNullOrWhiteSpace(recipientEmail))
            return;

        var now = Clock.GetUtcNow();

        // Invalidate any previous unused tokens for this user
        var activeTokens = await dbContext.PasswordResetTokens
            .Where(token => token.UserId == domainUser.Id && token.UsedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var existing in activeTokens)
        {
            existing.UsedAt = now;
        }

        // Generate cryptographically secure 256-bit random token and store only its SHA-256 hash
        var rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var tokenHash = ComputeTokenHash(rawToken);

        dbContext.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = domainUser.Id,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(ResetTokenExpiryMinutes),
            UsedAt = null
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            var resetUrl = BuildResetLink(rawToken);
            var template = PasswordEmailTemplates.BuildPasswordResetEmail(resetUrl, ResetTokenExpiryMinutes);
            await emailSender.SendEmailAsync(
                recipientEmail,
                template.Subject,
                template.HtmlBody,
                template.TextBody,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                "Password reset email delivery failed ({ExceptionType}).",
                exception.GetType().Name);
        }
    }

    public async Task<bool> ValidatePasswordResetTokenAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var tokenHash = ComputeTokenHash(token.Trim());
        var now = Clock.GetUtcNow();

        var record = await dbContext.PasswordResetTokens
            .AsNoTracking()
            .Include(item => item.User)
            .SingleOrDefaultAsync(item => item.TokenHash == tokenHash, cancellationToken);

        if (record is null || record.UsedAt.HasValue || record.ExpiresAt <= now)
            return false;

        if (!ConstantTimeEqualsHex(record.TokenHash, tokenHash))
            return false;

        return record.User is not null && record.User.IsActive;
    }

    public async Task<PasswordWorkflowResult> ResetPasswordAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(token))
            return Result(PasswordWorkflowStatus.InvalidToken);

        var tokenHash = ComputeTokenHash(token.Trim());
        var now = Clock.GetUtcNow();

        var record = await dbContext.PasswordResetTokens
            .SingleOrDefaultAsync(item => item.TokenHash == tokenHash, cancellationToken);

        if (record is null
            || record.UsedAt.HasValue
            || record.ExpiresAt <= now
            || !ConstantTimeEqualsHex(record.TokenHash, tokenHash))
        {
            return Result(PasswordWorkflowStatus.InvalidToken);
        }

        var domainUser = await dbContext.DomainUsers
            .SingleOrDefaultAsync(user => user.Id == record.UserId, cancellationToken);
        var identityUser = await userManager.FindByIdAsync(record.UserId.ToString());

        if (domainUser is null || !domainUser.IsActive || (identityUser is not null && !identityUser.IsActive))
            return Result(PasswordWorkflowStatus.InvalidToken);

        var policyErrors = await ValidatePasswordPolicyAsync(identityUser, newPassword);
        if (policyErrors.Count > 0)
            return Result(PasswordWorkflowStatus.PasswordPolicyFailed, policyErrors);

        var hasAmbientTransaction = dbContext.Database.CurrentTransaction is not null;
        var transaction = hasAmbientTransaction
            ? null
            : await dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            record.UsedAt = now;

            domainUser.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            domainUser.TokenVersion += 1;

            if (identityUser is not null)
            {
                identityUser.PasswordHash = userManager.PasswordHasher.HashPassword(identityUser, newPassword);
                identityUser.SecurityStamp = Guid.NewGuid().ToString("N").ToUpperInvariant();
                identityUser.AccessFailedCount = 0;
                identityUser.LockoutEnd = null;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction is not null)
                await transaction.RollbackAsync(cancellationToken);
            return Result(PasswordWorkflowStatus.InvalidToken);
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(domainUser.Email))
            {
                var confirmation = PasswordEmailTemplates.BuildPasswordChangedEmail();
                await emailSender.SendEmailAsync(
                    domainUser.Email,
                    confirmation.Subject,
                    confirmation.HtmlBody,
                    confirmation.TextBody,
                    cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Password changed confirmation email failed ({ExceptionType}).",
                exception.GetType().Name);
        }

        return Result(PasswordWorkflowStatus.Success);
    }

    public async Task SendAccountSetupLinkAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            throw new InvalidOperationException("The account to set up does not exist.");
        if (!user.IsActive)
            throw new InvalidOperationException("Cannot send a setup link for a deactivated account.");
        if (await userManager.HasPasswordAsync(user))
            throw new InvalidOperationException("The account already has a password.");
        if (string.IsNullOrWhiteSpace(user.Email))
            throw new InvalidOperationException("The account has no email address.");

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = BuildSetupLink(user.Email, encodedToken);
        var template = PasswordEmailTemplates.BuildAccountSetupEmail(link, ResetTokenExpiryMinutes);

        await emailSender.SendEmailAsync(
            user.Email,
            template.Subject,
            template.HtmlBody,
            template.TextBody,
            cancellationToken);
    }

    public async Task<PasswordWorkflowResult> CompleteAccountSetupAsync(
        string email,
        string encodedToken,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null)
            return Result(PasswordWorkflowStatus.UserNotFound);
        if (!user.IsActive)
            return Result(PasswordWorkflowStatus.AccountInactive);
        if (await userManager.HasPasswordAsync(user))
            return Result(PasswordWorkflowStatus.AccountAlreadySetup);
        if (!TryDecodeToken(encodedToken, out var token))
            return Result(PasswordWorkflowStatus.InvalidToken);

        var identityResult = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (identityResult.Succeeded)
        {
            var domainUser = await dbContext.DomainUsers
                .SingleOrDefaultAsync(candidate => candidate.Id == user.Id, cancellationToken);
            if (domainUser is not null)
            {
                domainUser.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
        return FromIdentityResult(identityResult);
    }

    public async Task<PasswordWorkflowResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return Result(PasswordWorkflowStatus.UserNotFound);
        if (!user.IsActive)
            return Result(PasswordWorkflowStatus.AccountInactive);

        var identityResult = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (identityResult.Succeeded)
        {
            var domainUser = await dbContext.DomainUsers
                .SingleOrDefaultAsync(candidate => candidate.Id == user.Id, cancellationToken);
            if (domainUser is not null)
            {
                domainUser.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
        return FromIdentityResult(identityResult, changingPassword: true);
    }

    private async Task<List<string>> ValidatePasswordPolicyAsync(
        ApplicationUser? user,
        string password)
    {
        var errors = new List<string>();
        if (string.IsNullOrEmpty(password) || Encoding.UTF8.GetByteCount(password) > 72)
        {
            errors.Add("Password must be between 8 and 72 UTF-8 bytes.");
            return errors;
        }

        if (user is not null && userManager.PasswordValidators.Count > 0)
        {
            foreach (var validator in userManager.PasswordValidators)
            {
                var result = await validator.ValidateAsync(userManager, user, password);
                if (!result.Succeeded)
                    errors.AddRange(result.Errors.Select(error => error.Description));
            }
            return errors;
        }

        if (password.Length < 8)
            errors.Add("Passwords must be at least 8 characters.");
        if (!password.Any(char.IsUpper))
            errors.Add("Passwords must have at least one uppercase ('A'-'Z').");
        if (!password.Any(char.IsLower))
            errors.Add("Passwords must have at least one lowercase ('a'-'z').");
        if (!password.Any(char.IsDigit))
            errors.Add("Passwords must have at least one digit ('0'-'9').");
        if (password.All(char.IsLetterOrDigit))
            errors.Add("Passwords must have at least one non alphanumeric character.");

        return errors;
    }

    private Uri ResolveFrontendUri()
    {
        var configuredBaseUrl = configuration["FRONTEND_URL"];
        if (string.IsNullOrWhiteSpace(configuredBaseUrl))
            configuredBaseUrl = configuration["FrontendBaseUrl"];

        if (!Uri.TryCreate(configuredBaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(baseUri.Query)
            || !string.IsNullOrEmpty(baseUri.Fragment))
        {
            throw new InvalidOperationException("FRONTEND_URL (or FrontendBaseUrl) must be a valid HTTP or HTTPS base URL.");
        }

        return baseUri;
    }

    private string BuildResetLink(string rawToken)
    {
        var baseUri = ResolveFrontendUri();
        return $"{baseUri.ToString().TrimEnd('/')}/reset-password?token={Uri.EscapeDataString(rawToken)}";
    }

    private string BuildSetupLink(string email, string encodedToken)
    {
        var baseUri = ResolveFrontendUri();
        return $"{baseUri.ToString().TrimEnd('/')}/setup-account"
            + $"?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(encodedToken)}";
    }

    public static string ComputeTokenHash(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static bool ConstantTimeEqualsHex(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(a.ToLowerInvariant()),
            Encoding.ASCII.GetBytes(b.ToLowerInvariant()));

    private static bool TryDecodeToken(string encodedToken, out string token)
    {
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encodedToken));
            return !string.IsNullOrWhiteSpace(token);
        }
        catch (FormatException)
        {
            token = string.Empty;
            return false;
        }
    }

    private static PasswordWorkflowResult FromIdentityResult(
        IdentityResult identityResult,
        bool changingPassword = false)
    {
        if (identityResult.Succeeded)
            return Result(PasswordWorkflowStatus.Success);

        var errors = identityResult.Errors.Select(error => error.Description).ToArray();
        if (changingPassword && identityResult.Errors.Any(error => error.Code == "PasswordMismatch"))
            return Result(PasswordWorkflowStatus.CurrentPasswordIncorrect, errors);
        if (identityResult.Errors.Any(error =>
                error.Code.StartsWith("Password", StringComparison.Ordinal)))
            return Result(PasswordWorkflowStatus.PasswordPolicyFailed, errors);
        if (identityResult.Errors.Any(error => error.Code == "InvalidToken"))
            return Result(PasswordWorkflowStatus.InvalidToken, errors);

        return Result(PasswordWorkflowStatus.Failed, errors);
    }

    private static PasswordWorkflowResult Result(
        PasswordWorkflowStatus status,
        IReadOnlyList<string>? errors = null) =>
        new(status, errors ?? Array.Empty<string>());
}
