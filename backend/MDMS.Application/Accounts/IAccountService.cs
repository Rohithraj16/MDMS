namespace MDMS.Application.Accounts;

public interface IAccountService
{
    Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default);

    Task<PasswordResetTokenStatus> ValidatePasswordResetTokenAsync(
        string token,
        CancellationToken cancellationToken = default);

    Task<AccountOperationResult> ResetPasswordAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default);

    Task<AccountOperationResult> GetProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<AccountOperationResult> UpdateProfileAsync(
        Guid userId,
        string name,
        string email,
        string phone,
        CancellationToken cancellationToken = default);

    Task<AccountOperationResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default);
}

public enum PasswordResetTokenStatus
{
    Valid,
    Expired,
    Used,
    Invalid
}

public enum AccountOperationCode
{
    Success,
    InvalidToken,
    ExpiredToken,
    UsedToken,
    InactiveUser,
    UserNotFound,
    CurrentPasswordIncorrect,
    EmailAlreadyInUse,
    InvalidPassword
}

public sealed record ProfileDetails(Guid Id, string Name, string Email, string Phone);

public sealed record AccountOperationResult(
    AccountOperationCode Code,
    ProfileDetails? Profile = null);
