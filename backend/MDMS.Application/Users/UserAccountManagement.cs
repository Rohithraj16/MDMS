using MDMS.Domain.Enums;

namespace MDMS.Application.Users;

public sealed record CreateUserCommand(string Name, string Email, string Role, Guid ZoneId);

public sealed record CreatedUserDto(Guid Id, string Name, string Email, Role Role, Guid ZoneId);

public enum UserAccountManagementOutcome
{
    Success,
    Forbidden,
    ValidationError,
    DuplicateEmail,
    ZoneNotFound,
    UserNotFound,
    PasswordAlreadySet
}

public sealed record UserAccountManagementResult(
    UserAccountManagementOutcome Outcome,
    CreatedUserDto? User = null,
    string? Error = null);

public interface IUserAccountManagementService
{
    Task<UserAccountManagementResult> CreateAsync(
        CreateUserCommand request,
        Role? actorRole,
        Guid? actorId,
        Guid? actorZoneId,
        string? invitedBy,
        CancellationToken cancellationToken = default);

    Task<UserAccountManagementResult> ResendInviteAsync(
        Guid userId,
        Role? actorRole,
        Guid? actorId,
        Guid? actorZoneId,
        string? invitedBy,
        CancellationToken cancellationToken = default);
}
