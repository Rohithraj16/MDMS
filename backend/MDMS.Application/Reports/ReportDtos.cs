using MDMS.Domain.Enums;

namespace MDMS.Application.Reports;

public sealed record DailyUsageDto(DateOnly Date, decimal ConsumptionKwh);

/// <summary>Summary statistics are calculated from each meter's daily consumption totals.</summary>
public sealed record MeterUsageSummaryDto(
    Guid MeterId,
    string MeterNumber,
    decimal TotalKwh,
    decimal AverageDailyKwh,
    decimal PeakDailyKwh);

public sealed record ZoneTrendDto(
    IReadOnlyList<DailyUsageDto> DailyUsage,
    IReadOnlyList<MeterUsageSummaryDto> MeterSummaries);

public sealed record ZoneConsumptionReportDto(
    Guid ZoneId,
    string ZoneName,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalUsageKwh,
    decimal AverageDailyUsageKwh,
    int MeterCount,
    IReadOnlyList<DailyUsageDto> DailyUsage,
    IReadOnlyList<MeterUsageSummaryDto> MeterSummaries);

public sealed record MeterReportDto(
    Guid MeterId,
    string MeterNumber,
    string OwnerName,
    Guid ZoneId,
    string ZoneName,
    MeterStatus Status,
    TariffCategory TariffCategory,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalConsumptionKwh,
    decimal AverageDailyKwh,
    decimal PeakDailyKwh,
    decimal LatestReadingKwh,
    DateTimeOffset? LatestReadingAt,
    IReadOnlyList<DailyUsageDto> DailyUsage);

public sealed record ZoneComparisonDto(Guid ZoneId, string ZoneName, decimal TotalConsumptionKwh);

public sealed record ZoneComparisonDetailDto(
    Guid ZoneId,
    string ZoneName,
    decimal CurrentConsumptionKwh,
    decimal PreviousConsumptionKwh,
    decimal? ChangePercent);

public sealed record EnterpriseComparisonReportDto(
    string Period,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalConsumptionKwh,
    decimal PreviousTotalConsumptionKwh,
    decimal AverageZoneConsumptionKwh,
    decimal? PeriodChangePercent,
    string? HighestZoneName,
    decimal HighestZoneConsumptionKwh,
    IReadOnlyList<ZoneComparisonDetailDto> Zones);

public enum ZoneComparisonPeriod
{
    Week,
    Month,
    Year
}
