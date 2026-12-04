namespace MDMS.Application.Dashboards;

public interface IDashboardQueries
{
    Task<EndUserDashboardDto?> GetEndUserAsync(
        Guid userId,
        DashboardRange range,
        CancellationToken cancellationToken = default);

    Task<ZoneDashboardDto?> GetZoneAsync(
        Guid zoneId,
        ZoneDashboardPeriod period,
        CancellationToken cancellationToken = default);
}
