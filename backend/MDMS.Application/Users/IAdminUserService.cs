using MDMS.Domain.Enums;

namespace MDMS.Application.Users;

public interface IAdminUserService
{
    Task<AdminCreateResult> CreateAdminAsync(
        CreateAdminCommand command,
        CancellationToken cancellationToken = default);
}

public sealed record CreateAdminCommand(
    string Name,
    string Email,
    string Phone,
    Role Role,
    Guid? ZoneId,
    string Password);

public enum AdminCreateOutcome
{
    Success,
    Forbidden,
    ValidationError,
    EmailAlreadyInUse,
    ZoneNotFound
}

public sealed record AdminCreateResult(
    AdminCreateOutcome Outcome,
    UserListItemDto? User = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);
