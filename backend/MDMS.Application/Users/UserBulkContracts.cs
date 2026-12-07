using MDMS.Domain.Enums;

namespace MDMS.Application.Users;

public sealed record BulkDeactivateUsersRequest(IReadOnlyList<Guid> UserIds);

public sealed record BulkDeactivateUserItemResult(
    Guid UserId,
    string? Email,
    string Outcome,
    bool Succeeded,
    string Message);

public sealed record BulkDeactivateUsersResult(
    int TotalRequested,
    int DeactivatedCount,
    int AlreadyDeactivatedCount,
    int FailedCount,
    IReadOnlyList<BulkDeactivateUserItemResult> Results);

public enum UserStatusMutationOutcome
{
    Success,
    NotFound,
    Forbidden,
    ValidationError
}

public sealed record UserStatusMutationResult(
    UserStatusMutationOutcome Outcome,
    UserListItemDto? User = null,
    string? Error = null);

public interface IUserBulkService
{
    Task<BulkDeactivateUsersResult> BulkDeactivateAsync(
        BulkDeactivateUsersRequest request,
        CancellationToken cancellationToken = default);

    Task<BulkDeactivateUsersResult> BulkActivateAsync(
        BulkDeactivateUsersRequest request,
        CancellationToken cancellationToken = default);

    Task<UserStatusMutationResult> UpdateStatusAsync(
        Guid userId,
        UserStatus targetStatus,
        CancellationToken cancellationToken = default);
}
