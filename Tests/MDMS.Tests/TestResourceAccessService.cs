using MDMS.Application.Access;

namespace MDMS.Tests;

internal sealed class TestResourceAccessService(
    ResourceAccessResult result = ResourceAccessResult.Allowed) : IResourceAccessService
{
    public Task<ResourceAccessResult> CheckZoneAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(result);

    public Task<ResourceAccessResult> CheckCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(result);

    public Task<ResourceAccessResult> CheckUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(result);

    public Task<ResourceAccessResult> CheckMeterAsync(
        Guid meterId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(result);
}
