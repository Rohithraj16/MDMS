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

public interface IUserBulkService
{
    Task<BulkDeactivateUsersResult> BulkDeactivateAsync(
        BulkDeactivateUsersRequest request,
        CancellationToken cancellationToken = default);
}
