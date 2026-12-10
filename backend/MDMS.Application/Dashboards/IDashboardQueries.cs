namespace MDMS.Application.Dashboards;

public interface IDashboardQueries
{
    Task<EndUserDashboardDto?> GetEndUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Compares the selected zone's current-month average daily consumption per active meter
    /// with the enterprise-wide average on the same basis.
    /// </summary>
    Task<ZoneDashboardDto?> GetZoneAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default);

    /// <summary>Returns current-month total consumption per zone for the enterprise chart.</summary>
    Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Returns total consumption per zone for the requested range.</summary>
    Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        ConsumptionRange range,
        CancellationToken cancellationToken = default);

    Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        ConsumptionRange range,
        Guid? adminUserId,
        CancellationToken cancellationToken = default) =>
        GetEnterpriseAsync(range, cancellationToken);

    /// <summary>Returns persisted zone map markers with customer, consumption, and critical alert metrics.</summary>
    Task<IReadOnlyList<EnterpriseMapZoneDto>> GetEnterpriseMapAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Returns the latest UTC reading date for the requested zone.</summary>
    Task<DateOnly?> GetZoneDataThroughAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Groups measured usage into the requested calendar range, returning zero for empty intervals.
    /// </summary>
    Task<IReadOnlyList<ConsumptionPointDto>?> GetConsumptionAsync(
        ConsumptionScope scope,
        Guid? id,
        ConsumptionRange range,
        CancellationToken cancellationToken = default);
}
