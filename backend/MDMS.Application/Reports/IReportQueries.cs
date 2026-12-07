namespace MDMS.Application.Reports;

public interface IReportQueries
{
    Task<ZoneTrendDto?> GetZoneTrendAsync(
        Guid zoneId,
        DateOnly? from,
        DateOnly? to,
        Guid? meterId = null,
        CancellationToken cancellationToken = default);

    Task<ZoneConsumptionReportDto?> GetZoneConsumptionReportAsync(
        Guid zoneId,
        DateOnly? from,
        DateOnly? to,
        Guid? meterId = null,
        CancellationToken cancellationToken = default);

    Task<MeterReportDto?> GetMeterReportAsync(
        Guid meterId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Compares total measured kWh per zone for the trailing seven days, current month-to-date,
    /// or current year-to-date, according to period.
    /// </summary>
    Task<IReadOnlyList<ZoneComparisonDto>> GetZoneComparisonAsync(
        ZoneComparisonPeriod period,
        CancellationToken cancellationToken = default);

    Task<EnterpriseComparisonReportDto> GetEnterpriseComparisonReportAsync(
        ZoneComparisonPeriod period,
        CancellationToken cancellationToken = default);
}
