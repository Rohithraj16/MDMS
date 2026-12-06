using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using MDMS.Application.Accounts;
using MDMS.Application.Email;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Accounts;

public sealed class AccountService(
    ApplicationDbContext dbContext,
    IEmailService emailService,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<AccountService> logger) : IAccountService
{
    private static readonly TimeSpan ResetTokenLifetime = TimeSpan.FromMinutes(30);
    private const int MinimumPasswordLength = 8;
    private const int MaximumPasswordUtf8Bytes = 72;

    public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = User.NormalizeEmail(email);
        var user = await dbContext.DomainUsers
            .SingleOrDefaultAsync(candidate => candidate.Email == normalizedEmail, cancellationToken);
        if (user is null || !user.IsActive)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        dbContext.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = HashToken(token),
            CreatedAt = now,
            ExpiresAt = now.Add(ResetTokenLifetime)
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        var frontendBaseUrl = configuration["FrontendBaseUrl"];
        if (!Uri.TryCreate(frontendBaseUrl, UriKind.Absolute, out var frontendUri)
            || (frontendUri.Scheme != Uri.UriSchemeHttps && frontendUri.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(frontendUri.Query)
            || !string.IsNullOrEmpty(frontendUri.Fragment))
        {
            logger.LogError("Password reset email was not sent because FrontendBaseUrl is missing or invalid.");
            return;
        }

        var resetUrl = $"{frontendUri.ToString().TrimEnd('/')}/reset-password/{Uri.EscapeDataString(token)}";
        var encodedUrl = HtmlEncoder.Default.Encode(resetUrl);
        var htmlBody = $"""
            <p>A password reset was requested for your MDMS account.</p>
            <p><a href="{encodedUrl}">Reset your password</a></p>
            <p>This link expires in 30 minutes. If you did not request a reset, you can ignore this email.</p>
            """;

        try
        {
            await emailService.SendAsync(
                user.Email,
                "Reset your MDMS password",
                htmlBody,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Password reset email could not be sent.");
        }
    }

    public async Task<PasswordResetTokenStatus> ValidatePasswordResetTokenAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return PasswordResetTokenStatus.Invalid;
        }

        var tokenHash = HashToken(token);
        var resetToken = await dbContext.PasswordResetTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == tokenHash, cancellationToken);
        if (resetToken is null)
        {
            return PasswordResetTokenStatus.Invalid;
        }

        if (resetToken.UsedAt.HasValue)
        {
            return PasswordResetTokenStatus.Used;
        }

        return resetToken.ExpiresAt <= timeProvider.GetUtcNow()
            ? PasswordResetTokenStatus.Expired
            : PasswordResetTokenStatus.Valid;
    }

    public async Task<AccountOperationResult> ResetPasswordAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidPassword(newPassword))
        {
            return new AccountOperationResult(AccountOperationCode.InvalidPassword);
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return new AccountOperationResult(AccountOperationCode.InvalidToken);
        }

        var tokenHash = HashToken(token);
        var now = timeProvider.GetUtcNow();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var resetToken = await dbContext.PasswordResetTokens
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == tokenHash, cancellationToken);
        if (resetToken is null)
        {
            return new AccountOperationResult(AccountOperationCode.InvalidToken);
        }

        if (resetToken.UsedAt.HasValue)
        {
            return new AccountOperationResult(AccountOperationCode.UsedToken);
        }

        if (resetToken.ExpiresAt <= now)
        {
            return new AccountOperationResult(AccountOperationCode.ExpiredToken);
        }

        resetToken.UsedAt = now;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            var status = await ValidatePasswordResetTokenAsync(token, cancellationToken);
            return new AccountOperationResult(ToOperationCode(status));
        }

        var user = await dbContext.DomainUsers
            .SingleOrDefaultAsync(candidate => candidate.Id == resetToken.UserId, cancellationToken);
        if (user is null)
        {
            return new AccountOperationResult(AccountOperationCode.UserNotFound);
        }

        if (!user.IsActive)
        {
            return new AccountOperationResult(AccountOperationCode.InactiveUser);
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AccountOperationResult(AccountOperationCode.Success);
    }

    public async Task<AccountOperationResult> UpdateProfileAsync(
        Guid userId,
        string name,
        string email,
        string phone,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.DomainUsers
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return new AccountOperationResult(AccountOperationCode.UserNotFound);
        }

        if (!user.IsActive)
        {
            return new AccountOperationResult(AccountOperationCode.InactiveUser);
        }

        var normalizedEmail = User.NormalizeEmail(email);
        var emailInUse = await dbContext.DomainUsers.AnyAsync(
            candidate => candidate.Id != userId && candidate.Email == normalizedEmail,
            cancellationToken);
        if (emailInUse)
        {
            return new AccountOperationResult(AccountOperationCode.EmailAlreadyInUse);
        }

        user.Name = name.Trim();
        user.Email = normalizedEmail;
        user.Phone = phone.Trim();
        await dbContext.SaveChangesAsync(cancellationToken);
        return new AccountOperationResult(
            AccountOperationCode.Success,
            new ProfileDetails(user.Id, user.Name, user.Email, user.Phone));
    }

    public async Task<AccountOperationResult> GetProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.DomainUsers
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return new AccountOperationResult(AccountOperationCode.UserNotFound);
        }

        if (!user.IsActive)
        {
            return new AccountOperationResult(AccountOperationCode.InactiveUser);
        }

        return new AccountOperationResult(
            AccountOperationCode.Success,
            new ProfileDetails(user.Id, user.Name, user.Email, user.Phone));
    }

    public async Task<AccountOperationResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidPassword(newPassword))
        {
            return new AccountOperationResult(AccountOperationCode.InvalidPassword);
        }

        var user = await dbContext.DomainUsers
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return new AccountOperationResult(AccountOperationCode.UserNotFound);
        }

        if (!user.IsActive)
        {
            return new AccountOperationResult(AccountOperationCode.InactiveUser);
        }

        if (!BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
        {
            return new AccountOperationResult(AccountOperationCode.CurrentPasswordIncorrect);
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new AccountOperationResult(AccountOperationCode.Success);
    }

    private static bool IsValidPassword(string password) =>
        password.Length >= MinimumPasswordLength
        && Encoding.UTF8.GetByteCount(password) <= MaximumPasswordUtf8Bytes;

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static AccountOperationCode ToOperationCode(PasswordResetTokenStatus status) =>
        status switch
        {
            PasswordResetTokenStatus.Expired => AccountOperationCode.ExpiredToken,
            PasswordResetTokenStatus.Used => AccountOperationCode.UsedToken,
            _ => AccountOperationCode.InvalidToken
        };
}
