using MDMS.Application.Common;
using MDMS.Application.Dashboards;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class DashboardQueries(ApplicationDbContext dbContext, TimeProvider timeProvider) : IDashboardQueries
{
    public async Task<EndUserDashboardDto?> GetEndUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.DomainUsers.AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new { item.Name, ZoneName = item.Zone == null ? null : item.Zone.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
            return null;

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var todayStart = ReadingConsumptionQuery.UtcMidnight(today);
        var tomorrowStart = ReadingConsumptionQuery.UtcMidnight(today.AddDays(1));
        var currentConsumption = await ReadingConsumptionQuery.Create(
                dbContext,
                todayStart,
                tomorrowStart,
                (reading, previousValue) => new
                {
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now,
                userId: userId)
            .SumAsync(row => (decimal?)row.ConsumptionKwh, cancellationToken);

        var latestReading = await dbContext.MeterReadings.AsNoTracking()
            .Where(reading => reading.Meter!.OwnerUserId == userId && reading.Timestamp <= now)
            .OrderByDescending(reading => reading.Timestamp)
            .Select(reading => new { reading.Timestamp, reading.Meter!.MeterNumber })
            .FirstOrDefaultAsync(cancellationToken);

        var currentMonth = new DateOnly(today.Year, today.Month, 1);
        var currentBill = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == userId && bill.BillingMonth == currentMonth)
            .Select(bill => new { bill.Amount, bill.DueDate })
            .SingleOrDefaultAsync(cancellationToken);
        var outstandingBalance = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == userId &&
                (bill.Status == BillStatus.Pending || bill.Status == BillStatus.Overdue))
            .SumAsync(bill => (decimal?)bill.Amount, cancellationToken) ?? 0m;
        var lastPayment = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == userId &&
                bill.Status == BillStatus.Paid && bill.PaidOn.HasValue)
            .OrderByDescending(bill => bill.PaidOn)
            .Select(bill => new { bill.Amount, PaidOn = bill.PaidOn!.Value })
            .FirstOrDefaultAsync(cancellationToken);

        return new EndUserDashboardDto(
            user.Name,
            user.ZoneName,
            today,
            latestReading?.Timestamp,
            latestReading?.MeterNumber,
            currentConsumption,
            currentBill?.Amount,
            currentBill?.DueDate,
            outstandingBalance,
            lastPayment?.Amount,
            lastPayment?.PaidOn);
    }

    public async Task<ZoneDashboardDto?> GetZoneAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.Zones.AsNoTracking().AnyAsync(zone => zone.Id == zoneId, cancellationToken))
            return null;

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1);
        var activeMeterCount = await dbContext.Meters.AsNoTracking()
            .CountAsync(meter => meter.ZoneId == zoneId && meter.Status == MeterStatus.Active, cancellationToken);

        var dailyMeterUsage = ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(monthStart),
                ReadingConsumptionQuery.UtcMidnight(monthEnd),
                (reading, previousValue) => new
                {
                    reading.MeterId,
                    ZoneId = reading.Meter!.ZoneId,
                    Date = reading.Timestamp.Date,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now,
                activeMetersOnly: true)
            .GroupBy(usage => new { usage.ZoneId, usage.MeterId, usage.Date })
            .Select(group => new
            {
                group.Key.ZoneId,
                group.Key.MeterId,
                ConsumptionKwh = group.Sum(usage => usage.ConsumptionKwh)
            });
        var meterAverages = dailyMeterUsage
            .GroupBy(usage => new { usage.ZoneId, usage.MeterId })
            .Select(group => new
            {
                group.Key.ZoneId,
                group.Key.MeterId,
                AverageDailyConsumptionKwh = group.Average(usage => usage.ConsumptionKwh)
            });

        var zoneAverage = await meterAverages
            .Where(usage => usage.ZoneId == zoneId)
            .AverageAsync(usage => (decimal?)usage.AverageDailyConsumptionKwh, cancellationToken);
        var enterpriseAverage = await meterAverages
            .AverageAsync(usage => (decimal?)usage.AverageDailyConsumptionKwh, cancellationToken);
        decimal? averageUsagePercent = enterpriseAverage is > 0m && zoneAverage.HasValue
            ? (zoneAverage.Value - enterpriseAverage.Value) / enterpriseAverage.Value * 100m
            : null;
        var pendingAlertCount = await dbContext.Alerts.AsNoTracking()
            .CountAsync(alert => alert.ZoneId == zoneId && alert.Status == AlertStatus.Open, cancellationToken);

        return new ZoneDashboardDto(
            activeMeterCount,
            zoneAverage,
            enterpriseAverage,
            averageUsagePercent,
            pendingAlertCount);
    }

    public async Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1);
        var totalZones = await dbContext.Zones.AsNoTracking().CountAsync(cancellationToken);
        var totalMeters = await dbContext.Meters.AsNoTracking().CountAsync(cancellationToken);
        var criticalAlertCount = await dbContext.Alerts.AsNoTracking()
            .CountAsync(alert =>
                alert.Severity == AlertSeverity.Critical && alert.Status != AlertStatus.Resolved,
                cancellationToken);

        var consumptionPerZone = await ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(monthStart),
                ReadingConsumptionQuery.UtcMidnight(monthEnd),
                (reading, previousValue) => new
                {
                    ZoneId = reading.Meter!.ZoneId,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now)
            .GroupBy(row => row.ZoneId)
            .Select(group => new { ZoneId = group.Key, TotalKwh = group.Sum(row => row.ConsumptionKwh) })
            .Join(
                dbContext.Zones.AsNoTracking(),
                usage => usage.ZoneId,
                zone => zone.Id,
                (usage, zone) => new { usage.ZoneId, zone.Name, usage.TotalKwh })
            .OrderBy(item => item.Name)
            .Select(item => new ZoneConsumptionDto(item.ZoneId, item.Name, item.TotalKwh))
            .ToListAsync(cancellationToken);

        var recentCriticalAlerts = await dbContext.Alerts.AsNoTracking()
            .Where(alert => alert.Severity == AlertSeverity.Critical &&
                alert.Status != AlertStatus.Resolved)
            .OrderByDescending(alert => alert.CreatedAt)
            .ThenBy(alert => alert.Id)
            .Take(5)
            .Select(alert => new CriticalAlertDto(
                alert.Id,
                alert.CreatedAt,
                alert.Severity,
                alert.Status,
                alert.Zone!.Name,
                alert.Meter!.MeterNumber))
            .ToListAsync(cancellationToken);

        return new EnterpriseDashboardDto(
            totalZones,
            totalMeters,
            criticalAlertCount,
            consumptionPerZone,
            recentCriticalAlerts);
    }

    public async Task<IReadOnlyList<ConsumptionPointDto>?> GetConsumptionAsync(
        ConsumptionScope scope,
        Guid? id,
        ConsumptionRange range,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(scope))
            throw new InvalidPagedQueryException("scope", "scope must be user, zone, or enterprise.");
        if (!Enum.IsDefined(range))
            throw new InvalidPagedQueryException("range", "range must be day, week, month, or year.");
        if (scope is ConsumptionScope.User or ConsumptionScope.Zone && !id.HasValue)
            throw new InvalidPagedQueryException("id", "id is required for user and zone scopes.");

        if (scope == ConsumptionScope.User &&
            !await dbContext.DomainUsers.AsNoTracking().AnyAsync(user => user.Id == id!.Value, cancellationToken))
            return null;
        if (scope == ConsumptionScope.Zone &&
            !await dbContext.Zones.AsNoTracking().AnyAsync(zone => zone.Id == id!.Value, cancellationToken))
            return null;

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var (from, toExclusive) = GetConsumptionRange(range, today);
        var usage = ReadingConsumptionQuery.Create(
            dbContext,
            ReadingConsumptionQuery.UtcMidnight(from),
            ReadingConsumptionQuery.UtcMidnight(toExclusive),
            (reading, previousValue) => new
            {
                reading.Timestamp,
                ConsumptionKwh = reading.Value - previousValue!.Value
            },
            now,
            userId: scope == ConsumptionScope.User ? id : null,
            zoneId: scope == ConsumptionScope.Zone ? id : null);
        switch (range)
        {
            case ConsumptionRange.Day:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Hour)
                    .OrderBy(group => group.Key)
                    .Select(group => new { Hour = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToListAsync(cancellationToken);
                return buckets.Select(group => new ConsumptionPointDto(
                    group.Hour.ToString("00") + ":00",
                    group.ValueKwh)).ToList();
            }
            case ConsumptionRange.Week:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Date)
                    .OrderBy(group => group.Key)
                    .Select(group => new { Date = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToListAsync(cancellationToken);
                return buckets.Select(group => new ConsumptionPointDto(
                    group.Date.ToString("yyyy-MM-dd"),
                    group.ValueKwh)).ToList();
            }
            case ConsumptionRange.Month:
            {
                var buckets = await usage
                    .GroupBy(row => ((row.Timestamp.Day - 1) / 7) + 1)
                    .OrderBy(group => group.Key)
                    .Select(group => new { Week = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToListAsync(cancellationToken);
                return buckets.Select(group => new ConsumptionPointDto(
                    "Week " + group.Week,
                    group.ValueKwh)).ToList();
            }
            case ConsumptionRange.Year:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Month)
                    .OrderBy(group => group.Key)
                    .Select(group => new { Month = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToListAsync(cancellationToken);
                return buckets.Select(group => new ConsumptionPointDto(
                    group.Month.ToString(),
                    group.ValueKwh)).ToList();
            }
            default:
                throw new InvalidPagedQueryException("range", "The requested range is not supported.");
        }
    }

    private static (DateOnly From, DateOnly ToExclusive) GetConsumptionRange(
        ConsumptionRange range,
        DateOnly today)
    {
        return range switch
        {
            ConsumptionRange.Day => (today, today.AddDays(1)),
            ConsumptionRange.Week => (today.AddDays(-6), today.AddDays(1)),
            ConsumptionRange.Month => (new DateOnly(today.Year, today.Month, 1),
                new DateOnly(today.Year, today.Month, 1).AddMonths(1)),
            ConsumptionRange.Year => (new DateOnly(today.Year, 1, 1), new DateOnly(today.Year + 1, 1, 1)),
            _ => throw new InvalidPagedQueryException("range", "The requested range is not supported.")
        };
    }
}
