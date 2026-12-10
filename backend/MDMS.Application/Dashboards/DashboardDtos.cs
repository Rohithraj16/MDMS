using MDMS.Application.Bills;
using MDMS.Application.Payments;
using MDMS.Domain.Enums;

namespace MDMS.Application.Dashboards;

public sealed record DashboardMeterStatusDto(
    Guid Id,
    string MeterNumber,
    string ZoneName,
    MeterStatus Status,
    TariffCategory TariffCategory,
    decimal LastReading,
    DateTimeOffset? LastReadingAt,
    string? DeactivatedReason = null);

public sealed record DashboardNotificationItemDto(
    Guid Id,
    NotificationType Type,
    string Message,
    bool IsRead,
    DateTimeOffset CreatedAt);

public sealed record DashboardAlertItemDto(
    Guid Id,
    string MeterNumber,
    AlertType Type,
    AlertSeverity Severity,
    AlertStatus Status,
    string? Details,
    DateTimeOffset CreatedAt);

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
    int UnreadAlertCount = 0,
    decimal? CurrentMonthConsumptionKwh = null,
    decimal? LatestReadingValue = null,
    int OpenMeterAlertCount = 0,
    int OpenSupportTicketCount = 0,
    IReadOnlyList<DashboardMeterStatusDto>? Meters = null,
    IReadOnlyList<BillListItemDto>? RecentBills = null,
    IReadOnlyList<PaymentHistoryItemDto>? RecentPayments = null,
    IReadOnlyList<DashboardNotificationItemDto>? RecentNotifications = null,
    IReadOnlyList<DashboardAlertItemDto>? RecentAlerts = null);

public sealed record DashboardOverdueCustomerDto(
    Guid CustomerId,
    string CustomerName,
    string Email,
    int OverdueBillCount,
    decimal OverdueAmount,
    DateOnly EarliestDueDate);

public sealed record DashboardActivityItemDto(
    Guid Id,
    string Action,
    string ActorName,
    string Resource,
    AuditLogStatus Status,
    DateTimeOffset Timestamp);

public sealed record EnterpriseZonePerformanceDto(
    Guid ZoneId,
    string ZoneName,
    int CustomerCount,
    int MeterCount,
    int ActiveMeterCount,
    decimal ConsumptionKwh,
    decimal BilledAmount,
    decimal CollectedAmount,
    decimal OutstandingAmount,
    decimal CollectionRatePercent,
    int CriticalAlertCount);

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
    int PendingAlertCount,
    int TotalCustomers = 0,
    int TotalMeters = 0,
    decimal TotalConsumptionKwh = 0m,
    int TotalBills = 0,
    decimal OutstandingAmount = 0m,
    int CriticalAlertCount = 0,
    string? AdminName = null,
    int InactiveMeters = 0,
    int FaultyOrRetiredMeters = 0,
    decimal CollectedAmount = 0m,
    decimal CollectionRatePercent = 0m,
    int OverdueCustomerCount = 0,
    DateTimeOffset? LastSyncedAt = null,
    IReadOnlyList<DashboardOverdueCustomerDto>? OverdueCustomers = null,
    IReadOnlyList<CriticalAlertDto>? RecentAlerts = null,
    IReadOnlyList<DashboardActivityItemDto>? RecentActivity = null);

public sealed record ZoneDashboardConsumptionPointDto(string Label, decimal UsageKwh);

public sealed record ZoneDashboardResponseDto(
    Guid ZoneId,
    string ZoneName,
    int ActiveMeters,
    decimal? AverageDailyUsageKwh,
    int PendingAlerts,
    string Period,
    DateOnly? DataThrough,
    IReadOnlyList<ZoneDashboardConsumptionPointDto> Consumption,
    int TotalCustomers = 0,
    int TotalBills = 0,
    decimal TotalConsumptionKwh = 0m,
    decimal OutstandingAmount = 0m,
    int CriticalAlerts = 0,
    string? AdminName = null,
    int TotalMeters = 0,
    int InactiveMeters = 0,
    int FaultyOrRetiredMeters = 0,
    decimal? AverageUsagePercent = null,
    decimal CollectedAmount = 0m,
    decimal CollectionRatePercent = 0m,
    int OverdueCustomerCount = 0,
    DateTimeOffset? LastSyncedAt = null,
    IReadOnlyList<DashboardOverdueCustomerDto>? OverdueCustomers = null,
    IReadOnlyList<CriticalAlertDto>? RecentAlerts = null,
    IReadOnlyList<DashboardActivityItemDto>? RecentActivity = null);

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
    IReadOnlyList<CriticalAlertDto> RecentCriticalAlerts,
    decimal TotalConsumptionKwh = 0m,
    int TotalBills = 0,
    decimal OutstandingAmount = 0m,
    decimal SuccessfulPaymentsAmount = 0m,
    int PaymentCount = 0,
    string? AdminName = null,
    int TotalCustomers = 0,
    int ActiveMeters = 0,
    int PendingApprovalCount = 0,
    int OpenSupportTicketCount = 0,
    int OverdueCustomerCount = 0,
    decimal CollectionRatePercent = 0m,
    DateTimeOffset? LastSyncedAt = null,
    IReadOnlyList<EnterpriseZonePerformanceDto>? ZonePerformance = null,
    IReadOnlyList<DashboardOverdueCustomerDto>? OverdueCustomers = null,
    IReadOnlyList<DashboardActivityItemDto>? RecentActivity = null);

public sealed record ConsumptionPointDto(string Label, decimal ValueKwh);

public sealed record EnterpriseMapZoneDto(
    Guid ZoneId,
    string ZoneName,
    double? Latitude,
    double? Longitude,
    int CustomerCount,
    decimal CurrentMonthConsumptionKwh,
    int CriticalAlertCount,
    IReadOnlyList<MapCriticalAlertDto>? RecentCriticalAlerts = null);

public sealed record MapCriticalAlertDto(Guid Id, DateTimeOffset CreatedAt, string MeterNumber, AlertType Rule, string? Details);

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
