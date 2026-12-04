using MDMS.Application.Common;
using MDMS.Application.Reports;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class ReportQueries(ApplicationDbContext dbContext, TimeProvider timeProvider) : IReportQueries
{
    public async Task<ZoneTrendDto?> GetZoneTrendAsync(
        Guid zoneId,
        DateOnly? from,
        DateOnly? to,
        Guid? meterId = null,
        CancellationToken cancellationToken = default)
    {
        if (!from.HasValue)
            throw new InvalidPagedQueryException("from", "from is required.");
        if (!to.HasValue)
            throw new InvalidPagedQueryException("to", "to is required.");
        if (from.Value > to.Value)
            throw new InvalidPagedQueryException("from", "from must be on or before to.");
        if (to.Value == DateOnly.MaxValue)
            throw new InvalidPagedQueryException("to", "to is outside the supported date range.");

        if (!await dbContext.Zones.AsNoTracking().AnyAsync(zone => zone.Id == zoneId, cancellationToken))
            return null;

        if (meterId.HasValue && !await dbContext.Meters.AsNoTracking()
                .AnyAsync(meter => meter.Id == meterId.Value && meter.ZoneId == zoneId, cancellationToken))
            return null;

        var usage = ReadingConsumptionQuery.Create(
            dbContext,
            ReadingConsumptionQuery.UtcMidnight(from.Value),
            ReadingConsumptionQuery.UtcMidnight(to.Value.AddDays(1)),
            (reading, previousValue) => new
            {
                reading.MeterId,
                MeterNumber = reading.Meter!.MeterNumber,
                reading.Timestamp,
                ConsumptionKwh = reading.Value - previousValue!.Value
            },
            timeProvider.GetUtcNow(),
            zoneId: zoneId);
        if (meterId.HasValue)
            usage = usage.Where(row => row.MeterId == meterId.Value);

        var dailyMeterUsage = usage
            .GroupBy(row => new
            {
                row.MeterId,
                row.MeterNumber,
                Date = row.Timestamp.Date
            })
            .Select(group => new
            {
                group.Key.MeterId,
                group.Key.MeterNumber,
                group.Key.Date,
                ConsumptionKwh = group.Sum(row => row.ConsumptionKwh)
            });

        var dailyUsage = await dailyMeterUsage
            .GroupBy(usageByMeter => usageByMeter.Date)
            .OrderBy(group => group.Key)
            .Select(group => new { Date = group.Key, ConsumptionKwh = group.Sum(item => item.ConsumptionKwh) })
            .ToListAsync(cancellationToken);

        var meterSummaries = await dailyMeterUsage
            .GroupBy(item => new { item.MeterId, item.MeterNumber })
            .OrderBy(group => group.Key.MeterNumber)
            .Select(group => new MeterUsageSummaryDto(
                group.Key.MeterId,
                group.Key.MeterNumber,
                group.Sum(item => item.ConsumptionKwh),
                group.Average(item => item.ConsumptionKwh),
                group.Max(item => item.ConsumptionKwh)))
            .ToListAsync(cancellationToken);

        return new ZoneTrendDto(
            dailyUsage.Select(item => new DailyUsageDto(DateOnly.FromDateTime(item.Date), item.ConsumptionKwh)).ToList(),
            meterSummaries);
    }

    public async Task<IReadOnlyList<ZoneComparisonDto>> GetZoneComparisonAsync(
        ZoneComparisonPeriod period,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(period))
            throw new InvalidPagedQueryException("period", "period must be week, month, or year.");

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var (from, toExclusive) = period switch
        {
            ZoneComparisonPeriod.Week => (today.AddDays(-6), today.AddDays(1)),
            ZoneComparisonPeriod.Month => (new DateOnly(today.Year, today.Month, 1),
                new DateOnly(today.Year, today.Month, 1).AddMonths(1)),
            ZoneComparisonPeriod.Year => (new DateOnly(today.Year, 1, 1), new DateOnly(today.Year + 1, 1, 1)),
            _ => throw new InvalidPagedQueryException("period", "The requested period is not supported.")
        };

        return await ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(from),
                ReadingConsumptionQuery.UtcMidnight(toExclusive),
                (reading, previousValue) => new
                {
                    ZoneId = reading.Meter!.ZoneId,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                timeProvider.GetUtcNow())
            .GroupBy(row => row.ZoneId)
            .Select(group => new { ZoneId = group.Key, TotalKwh = group.Sum(row => row.ConsumptionKwh) })
            .Join(
                dbContext.Zones.AsNoTracking(),
                usage => usage.ZoneId,
                zone => zone.Id,
                (usage, zone) => new { usage.ZoneId, zone.Name, usage.TotalKwh })
            .OrderBy(item => item.Name)
            .Select(item => new ZoneComparisonDto(item.ZoneId, item.Name, item.TotalKwh))
            .ToListAsync(cancellationToken);
    }
}
