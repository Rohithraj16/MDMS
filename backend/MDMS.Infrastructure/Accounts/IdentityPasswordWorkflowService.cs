using System.Text;
using System.Text.Encodings.Web;
using MDMS.Application.Accounts;
using MDMS.Application.Email;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Accounts;

public sealed class IdentityPasswordWorkflowService(
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender,
    IConfiguration configuration,
    ILogger<IdentityPasswordWorkflowService> logger) : IPasswordWorkflowService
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
            await SendPasswordLinkAsync(
                user,
                "reset-password",
                "Reset your MDMS password",
                "A password reset was requested for your MDMS account.",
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
        if (!TryDecodeToken(encodedToken, out var token))
            return Result(PasswordWorkflowStatus.InvalidToken);

        var identityResult = await userManager.ResetPasswordAsync(user, token, newPassword);
        return FromIdentityResult(identityResult);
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

        await SendPasswordLinkAsync(
            user,
            "setup-account",
            "Set up your MDMS account",
            "An MDMS account has been created for you. Set your password to finish setup.",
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

    private async Task SendPasswordLinkAsync(
        ApplicationUser user,
        string path,
        string subject,
        string intro,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
            throw new InvalidOperationException("The account has no email address.");

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = BuildLink(path, user.Email, encodedToken);
        var encodedLink = HtmlEncoder.Default.Encode(link);
        var body = $"""
            <p>{HtmlEncoder.Default.Encode(intro)}</p>
            <p><a href="{encodedLink}">Continue to your MDMS account</a></p>
            <p>This link expires in 30 minutes. If you did not request it, you can ignore this email.</p>
            """;

        await emailSender.SendEmailAsync(
            user.Email,
            subject,
            body,
            cancellationToken);
    }

    private string BuildLink(string path, string email, string encodedToken)
    {
        var configuredBaseUrl = configuration["FrontendBaseUrl"];
        if (!Uri.TryCreate(configuredBaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(baseUri.Query)
            || !string.IsNullOrEmpty(baseUri.Fragment))
        {
            throw new InvalidOperationException("FrontendBaseUrl must be a valid HTTP or HTTPS base URL.");
        }

        return $"{baseUri.ToString().TrimEnd('/')}/{path}"
            + $"?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(encodedToken)}";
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
