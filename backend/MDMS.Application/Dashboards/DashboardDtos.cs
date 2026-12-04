namespace MDMS.Application.Dashboards;

public enum DashboardRange
{
    Day,
    Week,
    Month,
    Year
}

public enum ZoneDashboardPeriod
{
    Weekly,
    Monthly
}

public sealed record DashboardConsumptionPointDto(string Label, decimal Value);
public sealed record ZoneConsumptionPointDto(string Label, decimal UsageKwh);

public sealed record EndUserDashboardDto(
    string UserName,
    decimal CurrentConsumption,
    decimal CurrentBill,
    int ActiveMeters,
    int UnreadAlerts,
    IReadOnlyList<DashboardConsumptionPointDto> Consumption);

public sealed record ZoneDashboardDto(
    Guid ZoneId,
    string ZoneName,
    int ActiveMeters,
    decimal AverageDailyUsageKwh,
    int PendingAlerts,
    string Period,
    DateOnly? DataThrough,
    IReadOnlyList<ZoneConsumptionPointDto> Consumption);
