namespace MDMS.Application.Access;

public interface IResourceAccessService
{
    Task<ResourceAccessResult> CheckZoneAsync(Guid zoneId, CancellationToken cancellationToken = default);
    Task<ResourceAccessResult> CheckUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<ResourceAccessResult> CheckCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);
    Task<ResourceAccessResult> CheckMeterAsync(Guid meterId, CancellationToken cancellationToken = default);
}

public enum ResourceAccessResult
{
    NotFound,
    Forbidden,
    Allowed
}
