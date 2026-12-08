using System.Text;
using System.Text.Encodings.Web;
using System.Security.Cryptography;
using MDMS.Application.Accounts;
using MDMS.Application.Email;
using MDMS.Domain.Entities;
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
    IEmailQueue emailQueue,
    IConfiguration configuration,
    ILogger<IdentityPasswordWorkflowService> logger,
    TimeProvider timeProvider) : IPasswordWorkflowService
{
    public async Task RequestPasswordResetAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null || !user.IsActive)
            return;

        try
        {
            var now = timeProvider.GetUtcNow();
            var rawToken = await CreateHashedTokenAsync(user.Id, now, TimeSpan.FromMinutes(30), cancellationToken);
            await SendLinkEmailAsync(
                user,
                "reset-password",
                "Reset your MDMS password",
                "A password reset was requested for your MDMS account.",
                rawToken,
                includeEmail: false,
                queueEmail: true,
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

    public async Task<PasswordWorkflowResult> ResetPasswordAsync(
        string rawToken,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length > 256)
            return Result(PasswordWorkflowStatus.InvalidToken);

        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
        var now = timeProvider.GetUtcNow();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var resetToken = await dbContext.PasswordResetTokens.SingleOrDefaultAsync(
            item => item.TokenHash == tokenHash && item.UsedAt == null && item.ExpiresAt > now,
            cancellationToken);
        if (resetToken is null)
            return Result(PasswordWorkflowStatus.InvalidToken);

        var user = await userManager.FindByIdAsync(resetToken.UserId.ToString());
        if (user is null || !user.IsActive)
            return Result(PasswordWorkflowStatus.InvalidToken);

        var passwordErrors = new List<string>();
        foreach (var validator in userManager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(userManager, user, newPassword);
            if (!validation.Succeeded)
                passwordErrors.AddRange(validation.Errors.Select(error => error.Description));
        }
        if (passwordErrors.Count > 0)
            return Result(PasswordWorkflowStatus.PasswordPolicyFailed, passwordErrors);

        user.PasswordHash = userManager.PasswordHasher.HashPassword(user, newPassword);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        var update = await userManager.UpdateAsync(user);
        if (!update.Succeeded)
            return FromIdentityResult(update);

        resetToken.UsedAt = now;
        await dbContext.PasswordResetTokens
            .Where(item => item.UserId == user.Id && item.Id != resetToken.Id && item.UsedAt == null)
            .ExecuteUpdateAsync(builder => builder.SetProperty(item => item.UsedAt, now), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result(PasswordWorkflowStatus.Success);
    }

    public async Task SendAccountSetupLinkAsync(
        Guid userId,
        CancellationToken cancellationToken = default,
        string? invitedBy = null)
    {
        try
        {
            var invitation = await PrepareAccountSetupInviteAsync(userId, invitedBy, cancellationToken);
            await QueueAccountSetupInviteAsync(invitation, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError("Account invitation email could not be queued ({ExceptionType}).", exception.GetType().Name);
        }
    }

    public async Task<PreparedAccountSetupInvite> PrepareAccountSetupInviteAsync(
        Guid userId,
        string? invitedBy = null,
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

        var now = timeProvider.GetUtcNow();
        var rawToken = await CreateHashedTokenAsync(user.Id, now, TimeSpan.FromHours(48), cancellationToken);
        var inviter = string.IsNullOrWhiteSpace(invitedBy) ? "an MDMS administrator" : invitedBy.Trim();
        var link = BuildLink("reset-password", null, rawToken);
        var body = $"""
            <h1>Welcome to MDMS</h1>
            <p>{HtmlEncoder.Default.Encode(inviter)} invited you to create your MDMS account.</p>
            <p><a href="{HtmlEncoder.Default.Encode(link)}" style="display:inline-block;padding:12px 20px;background:#2563eb;color:#fff;text-decoration:none;border-radius:6px">Set your password</a></p>
            <p>This invitation expires in 48 hours. If you were not expecting it, you can ignore this email.</p>
            """;
        return new PreparedAccountSetupInvite(user.Email, "You are invited to MDMS", body);
    }

    public Task QueueAccountSetupInviteAsync(
        PreparedAccountSetupInvite invitation,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (!emailQueue.TryEnqueue(invitation.Email, invitation.Subject, invitation.HtmlBody))
                throw new InvalidOperationException("The invitation email queue is unavailable.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError("Account invitation email could not be queued ({ExceptionType}).", exception.GetType().Name);
        }
        return Task.CompletedTask;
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
        return FromIdentityResult(identityResult, changingPassword: true);
    }

    private async Task<string> CreateHashedTokenAsync(
        Guid userId,
        DateTimeOffset createdAt,
        TimeSpan lifetime,
        CancellationToken cancellationToken)
    {
        var rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
        await dbContext.PasswordResetTokens
            .Where(item => item.UserId == userId && item.UsedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.UsedAt, createdAt), cancellationToken);
        dbContext.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = createdAt.Add(lifetime),
            CreatedAt = createdAt
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        return rawToken;
    }

    private async Task SendLinkEmailAsync(
        ApplicationUser user,
        string path,
        string subject,
        string intro,
        string encodedToken,
        bool includeEmail,
        bool queueEmail,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
            throw new InvalidOperationException("The account has no email address.");

        var link = BuildLink(path, includeEmail ? user.Email : null, encodedToken);
        var encodedLink = HtmlEncoder.Default.Encode(link);
        var body = $"""
            <h1>MDMS</h1>
            <p>{HtmlEncoder.Default.Encode(intro)}</p>
            <p><a href="{encodedLink}" style="display:inline-block;padding:12px 20px;background:#2563eb;color:#fff;text-decoration:none;border-radius:6px">Reset password</a></p>
            <p>This link expires in 30 minutes. If you did not request this email, you can ignore it.</p>
            """;

        if (queueEmail)
        {
            if (!emailQueue.TryEnqueue(user.Email, subject, body))
                throw new InvalidOperationException("The password recovery email queue is unavailable.");
            return;
        }

        await emailSender.SendEmailAsync(user.Email, subject, body, cancellationToken);
    }

    private string BuildLink(string path, string? email, string encodedToken)
    {
        var configuredBaseUrl = configuration["FrontendBaseUrl"];
        if (!Uri.TryCreate(configuredBaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(baseUri.Query)
            || !string.IsNullOrEmpty(baseUri.Fragment))
        {
            throw new InvalidOperationException("FrontendBaseUrl must be a valid HTTP or HTTPS base URL.");
        }

        var emailQuery = email is null ? string.Empty : $"email={Uri.EscapeDataString(email)}&";
        return $"{baseUri.ToString().TrimEnd('/')}/{path}?{emailQuery}token={Uri.EscapeDataString(encodedToken)}";
    }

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
