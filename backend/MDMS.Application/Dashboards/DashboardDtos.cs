using MDMS.Domain.Enums;

namespace MDMS.Application.Dashboards;

public sealed record EndUserDashboardDto(
    string UserName,
    string? ZoneName,
    DateOnly Today,
    DateTimeOffset? LastSyncedTime,
    string? DataSourceMeterNumber,
    decimal? CurrentConsumptionKwh,
    decimal? ThisMonthBillAmount,
    DateOnly? ThisMonthBillDueDate,
    decimal OutstandingBalance,
    decimal? LastPaymentAmount,
    DateTimeOffset? LastPaymentPaidOn,
    int ActiveMeterCount = 0,
    int UnreadAlertCount = 0);

/// <summary>
/// Reports monthly average daily consumption per active meter. AverageUsagePercent is
/// ((zone average - enterprise average) / enterprise average) * 100; it is null when
/// the enterprise baseline is zero or the zone has no measured consumption. Averages
/// include only active meters with recorded readings; missing readings are not treated as zero.
/// </summary>
public sealed record ZoneDashboardDto(
    int ActiveMeterCount,
    decimal? AverageDailyConsumptionPerActiveMeterKwh,
    decimal? EnterpriseAverageDailyConsumptionPerActiveMeterKwh,
    decimal? AverageUsagePercent,
    int PendingAlertCount);

public sealed record ZoneDashboardConsumptionPointDto(string Label, decimal UsageKwh);

public sealed record ZoneDashboardResponseDto(
    Guid ZoneId,
    string ZoneName,
    int ActiveMeters,
    decimal? AverageDailyUsageKwh,
    int PendingAlerts,
    string Period,
    DateOnly? DataThrough,
    IReadOnlyList<ZoneDashboardConsumptionPointDto> Consumption);

public sealed record ZoneConsumptionDto(Guid ZoneId, string ZoneName, decimal TotalConsumptionKwh);

public sealed record CriticalAlertDto(
    Guid Id,
    DateTimeOffset CreatedAt,
    AlertSeverity Severity,
    AlertStatus Status,
    string ZoneName,
    string MeterNumber);

/// <summary>
/// The consumption chart contains current-month-to-date total kWh per zone, not per-meter
/// averages. Zones without measured consumption are omitted.
/// </summary>
public sealed record EnterpriseDashboardDto(
    int TotalZones,
    int TotalMeters,
    int CriticalAlertCount,
    IReadOnlyList<ZoneConsumptionDto> ConsumptionPerZone,
    IReadOnlyList<CriticalAlertDto> RecentCriticalAlerts);

public sealed record ConsumptionPointDto(string Label, decimal ValueKwh);

public sealed record EnterpriseMapZoneDto(
    Guid ZoneId,
    string ZoneName,
    double? Latitude,
    double? Longitude,
    int CustomerCount,
    decimal CurrentMonthConsumptionKwh,
    int CriticalAlertCount);

public enum ConsumptionScope
{
    User,
    Zone,
    Enterprise
}

public enum ConsumptionRange
{
    Day,
    Week,
    Month,
    Year
}
