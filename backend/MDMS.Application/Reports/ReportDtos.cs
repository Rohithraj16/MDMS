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

public sealed record ZoneComparisonDto(Guid ZoneId, string ZoneName, decimal TotalConsumptionKwh);

public enum ZoneComparisonPeriod
{
    Week,
    Month,
    Year
}
