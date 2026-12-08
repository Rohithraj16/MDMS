using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Reports;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class ReportQueries(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IReportQueries
{
    public ReportQueries(ApplicationDbContext dbContext, TimeProvider timeProvider)
        : this(dbContext, new EnterpriseFallbackUser(), timeProvider)
    {
    }

    public async Task<ZoneTrendDto?> GetZoneTrendAsync(
        Guid zoneId,
        DateOnly? from,
        DateOnly? to,
        Guid? meterId = null,
        CancellationToken cancellationToken = default)
    {
        var report = await GetZoneConsumptionReportAsync(zoneId, from, to, meterId, cancellationToken);
        return report is null ? null : new ZoneTrendDto(report.DailyUsage, report.MeterSummaries);
    }

    public async Task<ZoneConsumptionReportDto?> GetZoneConsumptionReportAsync(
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

        var zone = await dbContext.Zones.AsNoTracking()
            .ApplyAccessScope(currentUser, z => (Guid?)z.Id, z => (Guid?)z.Id)
            .Where(z => z.Id == zoneId)
            .Select(z => new { z.Id, z.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (zone is null)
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

        var dailyDtos = dailyUsage
            .Select(item => new DailyUsageDto(DateOnly.FromDateTime(item.Date), item.ConsumptionKwh))
            .ToList();
        var totalUsage = meterSummaries.Sum(m => m.TotalKwh);
        var averageDaily = dailyDtos.Count > 0 ? totalUsage / dailyDtos.Count : 0m;

        return new ZoneConsumptionReportDto(
            zone.Id,
            zone.Name,
            from.Value,
            to.Value,
            totalUsage,
            averageDaily,
            meterSummaries.Count,
            dailyDtos,
            meterSummaries);
    }

    public async Task<MeterReportDto?> GetMeterReportAsync(
        Guid meterId,
        DateOnly? from,
        DateOnly? to,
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

        var meter = await dbContext.Meters.AsNoTracking()
            .ApplyAccessScope(currentUser, m => (Guid?)m.ZoneId, m => (Guid?)m.OwnerUserId)
            .Where(m => m.Id == meterId)
            .Select(m => new
            {
                m.Id,
                m.MeterNumber,
                OwnerName = dbContext.Users.Where(user => user.Id == m.OwnerUserId)
                    .Select(user => user.FullName).FirstOrDefault()!,
                m.ZoneId,
                ZoneName = m.Zone!.Name,
                m.Status,
                m.TariffCategory,
                m.LastReading
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (meter is null)
            return null;

        var now = timeProvider.GetUtcNow();
        var latestReadingAt = await dbContext.MeterReadings.AsNoTracking()
            .Where(r => r.MeterId == meterId && r.Timestamp <= now)
            .MaxAsync(r => (DateTimeOffset?)r.Timestamp, cancellationToken);

        var dailyUsage = await ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(from.Value),
                ReadingConsumptionQuery.UtcMidnight(to.Value.AddDays(1)),
                (reading, previousValue) => new
                {
                    reading.MeterId,
                    Date = reading.Timestamp.Date,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now,
                zoneId: meter.ZoneId)
            .Where(row => row.MeterId == meterId)
            .GroupBy(row => row.Date)
            .OrderBy(group => group.Key)
            .Select(group => new { Date = group.Key, ConsumptionKwh = group.Sum(row => row.ConsumptionKwh) })
            .ToListAsync(cancellationToken);

        var dailyDtos = dailyUsage
            .Select(item => new DailyUsageDto(DateOnly.FromDateTime(item.Date), item.ConsumptionKwh))
            .ToList();
        var total = dailyDtos.Sum(d => d.ConsumptionKwh);
        var avg = dailyDtos.Count > 0 ? total / dailyDtos.Count : 0m;
        var peak = dailyDtos.Count > 0 ? dailyDtos.Max(d => d.ConsumptionKwh) : 0m;

        return new MeterReportDto(
            meter.Id,
            meter.MeterNumber,
            meter.OwnerName,
            meter.ZoneId,
            meter.ZoneName,
            meter.Status,
            meter.TariffCategory,
            from.Value,
            to.Value,
            total,
            avg,
            peak,
            meter.LastReading,
            latestReadingAt,
            dailyDtos);
    }

    public async Task<IReadOnlyList<ZoneComparisonDto>> GetZoneComparisonAsync(
        ZoneComparisonPeriod period,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(period))
            throw new InvalidPagedQueryException("period", "period must be week, month, or year.");

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var (from, toExclusive, _, _) = GetComparisonRanges(period, today);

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

    public async Task<EnterpriseComparisonReportDto> GetEnterpriseComparisonReportAsync(
        ZoneComparisonPeriod period,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(period))
            throw new InvalidPagedQueryException("period", "period must be week, month, or year.");

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var (from, toExclusive, prevFrom, prevToExclusive) = GetComparisonRanges(period, today);

        var currentByZone = await ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(from),
                ReadingConsumptionQuery.UtcMidnight(toExclusive),
                (reading, previousValue) => new
                {
                    ZoneId = reading.Meter!.ZoneId,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now)
            .GroupBy(row => row.ZoneId)
            .Select(group => new { ZoneId = group.Key, TotalKwh = group.Sum(row => row.ConsumptionKwh) })
            .ToDictionaryAsync(item => item.ZoneId, item => item.TotalKwh, cancellationToken);

        var previousByZone = await ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(prevFrom),
                ReadingConsumptionQuery.UtcMidnight(prevToExclusive),
                (reading, previousValue) => new
                {
                    ZoneId = reading.Meter!.ZoneId,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now)
            .GroupBy(row => row.ZoneId)
            .Select(group => new { ZoneId = group.Key, TotalKwh = group.Sum(row => row.ConsumptionKwh) })
            .ToDictionaryAsync(item => item.ZoneId, item => item.TotalKwh, cancellationToken);

        var zones = await dbContext.Zones.AsNoTracking()
            .OrderBy(zone => zone.Name)
            .ThenBy(zone => zone.Id)
            .Select(zone => new { zone.Id, zone.Name })
            .ToListAsync(cancellationToken);

        var zoneDetails = zones.Select(zone =>
        {
            var current = currentByZone.GetValueOrDefault(zone.Id, 0m);
            var previous = previousByZone.GetValueOrDefault(zone.Id, 0m);
            decimal? changePercent = previous > 0m ? decimal.Round((current - previous) / previous * 100m, 2) : null;
            return new ZoneComparisonDetailDto(zone.Id, zone.Name, current, previous, changePercent);
        }).ToList();

        var totalCurrent = zoneDetails.Sum(z => z.CurrentConsumptionKwh);
        var totalPrevious = zoneDetails.Sum(z => z.PreviousConsumptionKwh);
        var avgZone = zoneDetails.Count > 0 ? totalCurrent / zoneDetails.Count : 0m;
        decimal? periodChange = totalPrevious > 0m
            ? decimal.Round((totalCurrent - totalPrevious) / totalPrevious * 100m, 2)
            : null;
        var highest = zoneDetails.OrderByDescending(z => z.CurrentConsumptionKwh).FirstOrDefault();

        return new EnterpriseComparisonReportDto(
            period.ToString(),
            from,
            toExclusive.AddDays(-1),
            totalCurrent,
            totalPrevious,
            avgZone,
            periodChange,
            highest?.ZoneName,
            highest?.CurrentConsumptionKwh ?? 0m,
            zoneDetails);
    }

    private static (DateOnly From, DateOnly ToExclusive, DateOnly PrevFrom, DateOnly PrevToExclusive) GetComparisonRanges(
        ZoneComparisonPeriod period,
        DateOnly today)
    {
        return period switch
        {
            ZoneComparisonPeriod.Week => (
                today.AddDays(-6),
                today.AddDays(1),
                today.AddDays(-13),
                today.AddDays(-6)),
            ZoneComparisonPeriod.Month => (
                new DateOnly(today.Year, today.Month, 1),
                new DateOnly(today.Year, today.Month, 1).AddMonths(1),
                new DateOnly(today.Year, today.Month, 1).AddMonths(-1),
                new DateOnly(today.Year, today.Month, 1)),
            ZoneComparisonPeriod.Year => (
                new DateOnly(today.Year, 1, 1),
                new DateOnly(today.Year + 1, 1, 1),
                new DateOnly(today.Year - 1, 1, 1),
                new DateOnly(today.Year, 1, 1)),
            _ => throw new InvalidPagedQueryException("period", "The requested period is not supported.")
        };
    }

    private sealed class EnterpriseFallbackUser : ICurrentUser
    {
        public Guid? UserId => null;
        public MDMS.Domain.Enums.Role? Role => MDMS.Domain.Enums.Role.Enterprise;
        public Guid? ZoneId => null;
    }
}
