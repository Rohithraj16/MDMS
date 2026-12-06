namespace MDMS.Application.Accounts;

public interface IAccountService
{
    Task<AccountOperationResult> GetProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<AccountOperationResult> UpdateProfileAsync(
        Guid userId,
        string name,
        string email,
        string phone,
        CancellationToken cancellationToken = default);
}

public enum AccountOperationCode
{
    Success,
    InactiveUser,
    UserNotFound,
    EmailAlreadyInUse
}

public sealed record ProfileDetails(Guid Id, string Name, string Email, string Phone);

public sealed record AccountOperationResult(
    AccountOperationCode Code,
    ProfileDetails? Profile = null);
