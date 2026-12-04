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

    /// <summary>
    /// Groups measured usage into the requested calendar range. Buckets with no recorded
    /// readings are omitted rather than filled with fabricated zero values.
    /// </summary>
    Task<IReadOnlyList<ConsumptionPointDto>?> GetConsumptionAsync(
        ConsumptionScope scope,
        Guid? id,
        ConsumptionRange range,
        CancellationToken cancellationToken = default);
}
