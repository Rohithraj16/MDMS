namespace MDMS.Application.Accounts;

public interface IPasswordWorkflowService
{
    Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default);

    Task<PasswordWorkflowResult> ResetPasswordAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default);

    Task SendAccountSetupLinkAsync(
        Guid userId,
        CancellationToken cancellationToken = default,
        string? invitedBy = null);

    Task<PreparedAccountSetupInvite> PrepareAccountSetupInviteAsync(
        Guid userId,
        string? invitedBy = null,
        CancellationToken cancellationToken = default);

    Task QueueAccountSetupInviteAsync(
        PreparedAccountSetupInvite invitation,
        CancellationToken cancellationToken = default);

    Task<PasswordWorkflowResult> CompleteAccountSetupAsync(
        string email,
        string encodedToken,
        string newPassword,
        CancellationToken cancellationToken = default);

    Task<PasswordWorkflowResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default);
}

public sealed record PreparedAccountSetupInvite(string Email, string Subject, string HtmlBody);

public enum PasswordWorkflowStatus
{
    Success,
    InvalidToken,
    UserNotFound,
    AccountInactive,
    AccountAlreadySetup,
    CurrentPasswordIncorrect,
    PasswordPolicyFailed,
    Failed
}

public sealed record PasswordWorkflowResult(
    PasswordWorkflowStatus Status,
    IReadOnlyList<string> Errors);
