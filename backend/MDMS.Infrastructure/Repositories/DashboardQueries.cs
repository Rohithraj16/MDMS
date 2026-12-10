using System.Globalization;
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
        var activeMeterCount = await dbContext.Meters.AsNoTracking()
            .CountAsync(meter => meter.OwnerUserId == userId && meter.Status == MeterStatus.Active, cancellationToken);
        var unreadAlertCount = await dbContext.Notifications.AsNoTracking()
            .CountAsync(notification => notification.UserId == userId && !notification.IsRead, cancellationToken);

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
            lastPayment?.PaidOn,
            activeMeterCount,
            unreadAlertCount);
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

    public Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        CancellationToken cancellationToken = default) =>
        GetEnterpriseAsync(ConsumptionRange.Month, cancellationToken);

    public async Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        ConsumptionRange range,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(range))
            throw new InvalidPagedQueryException("range", "range must be day, week, month, or year.");

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var (from, toExclusive) = GetConsumptionRange(range, today);
        var totalZones = await dbContext.Zones.AsNoTracking().CountAsync(cancellationToken);
        var totalMeters = await dbContext.Meters.AsNoTracking().CountAsync(cancellationToken);
        var criticalAlertCount = await dbContext.Alerts.AsNoTracking()
            .CountAsync(alert =>
                alert.Severity == AlertSeverity.Critical && alert.Status != AlertStatus.Resolved,
                cancellationToken);

        var usageByZone = await ReadingConsumptionQuery.Create(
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

        var zones = await dbContext.Zones.AsNoTracking()
            .OrderBy(zone => zone.Name)
            .ThenBy(zone => zone.Id)
            .Select(zone => new { zone.Id, zone.Name })
            .ToListAsync(cancellationToken);

        var consumptionPerZone = zones
            .Select(zone => new ZoneConsumptionDto(
                zone.Id,
                zone.Name,
                usageByZone.GetValueOrDefault(zone.Id, 0m)))
            .ToList();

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

    public async Task<IReadOnlyList<EnterpriseMapZoneDto>> GetEnterpriseMapAsync(
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1);

        var usageByZone = await ReadingConsumptionQuery.Create(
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
            .ToDictionaryAsync(item => item.ZoneId, item => item.TotalKwh, cancellationToken);

        var zones = await dbContext.Zones.AsNoTracking()
            .OrderBy(zone => zone.Name)
            .ThenBy(zone => zone.Id)
            .Select(zone => new
            {
                zone.Id,
                zone.Name,
                zone.Latitude,
                zone.Longitude,
                CustomerCount = zone.Users.Count(user => user.Role == Role.EndUser),
                CriticalAlertCount = zone.Alerts.Count(alert =>
                    alert.Severity == AlertSeverity.Critical && alert.Status != AlertStatus.Resolved)
            })
            .ToListAsync(cancellationToken);

        return zones
            .Select(zone => new EnterpriseMapZoneDto(
                zone.Id,
                zone.Name,
                (double?)zone.Latitude,
                (double?)zone.Longitude,
                zone.CustomerCount,
                usageByZone.GetValueOrDefault(zone.Id, 0m),
                zone.CriticalAlertCount))
            .ToList();
    }

    public async Task<DateOnly?> GetZoneDataThroughAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var latestTimestamp = await dbContext.MeterReadings.AsNoTracking()
            .Where(reading => reading.Meter!.ZoneId == zoneId && reading.Timestamp <= now)
            .MaxAsync(reading => (DateTimeOffset?)reading.Timestamp, cancellationToken);
        return latestTimestamp.HasValue ? DateOnly.FromDateTime(latestTimestamp.Value.UtcDateTime) : null;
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
            (reading, previousValue) => new ConsumptionUsageRow
            {
                Timestamp = reading.Timestamp,
                ConsumptionKwh = reading.Value - previousValue!.Value
            },
            now,
            userId: scope == ConsumptionScope.User ? id : null,
            zoneId: scope == ConsumptionScope.Zone ? id : null);

        if (string.Equals(dbContext.Database.ProviderName, "Microsoft.EntityFrameworkCore.Sqlite", StringComparison.Ordinal))
        {
            var rows = await usage.ToListAsync(cancellationToken);
            return BuildConsumptionSeries(range, from, today, rows);
        }

        switch (range)
        {
            case ConsumptionRange.Day:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Hour)
                    .Select(group => new { Hour = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToDictionaryAsync(group => group.Hour, group => group.ValueKwh, cancellationToken);
                return BuildDaySeries(buckets);
            }
            case ConsumptionRange.Week:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Date)
                    .Select(group => new { Date = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToListAsync(cancellationToken);
                return BuildWeekSeries(from, buckets.ToDictionary(
                    bucket => DateOnly.FromDateTime(bucket.Date),
                    bucket => bucket.ValueKwh));
            }
            case ConsumptionRange.Month:
            {
                var buckets = await usage
                    .GroupBy(row => ((row.Timestamp.Day - 1) / 7) + 1)
                    .Select(group => new { Week = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToDictionaryAsync(group => group.Week, group => group.ValueKwh, cancellationToken);
                return BuildMonthSeries(today, buckets);
            }
            case ConsumptionRange.Year:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Month)
                    .Select(group => new { Month = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToDictionaryAsync(group => group.Month, group => group.ValueKwh, cancellationToken);
                return BuildYearSeries(buckets);
            }
            default:
                throw new InvalidPagedQueryException("range", "The requested range is not supported.");
        }
    }

    private static IReadOnlyList<ConsumptionPointDto> BuildConsumptionSeries(
        ConsumptionRange range,
        DateOnly from,
        DateOnly today,
        IReadOnlyList<ConsumptionUsageRow> rows)
    {
        return range switch
        {
            ConsumptionRange.Day => BuildDaySeries(rows
                .GroupBy(row => row.Timestamp.UtcDateTime.Hour)
                .ToDictionary(group => group.Key, group => group.Sum(row => row.ConsumptionKwh))),
            ConsumptionRange.Week => BuildWeekSeries(from, rows
                .GroupBy(row => DateOnly.FromDateTime(row.Timestamp.UtcDateTime))
                .ToDictionary(group => group.Key, group => group.Sum(row => row.ConsumptionKwh))),
            ConsumptionRange.Month => BuildMonthSeries(today, rows
                .GroupBy(row => ((row.Timestamp.UtcDateTime.Day - 1) / 7) + 1)
                .ToDictionary(group => group.Key, group => group.Sum(row => row.ConsumptionKwh))),
            ConsumptionRange.Year => BuildYearSeries(rows
                .GroupBy(row => row.Timestamp.UtcDateTime.Month)
                .ToDictionary(group => group.Key, group => group.Sum(row => row.ConsumptionKwh))),
            _ => throw new InvalidPagedQueryException("range", "The requested range is not supported.")
        };
    }

    private static IReadOnlyList<ConsumptionPointDto> BuildDaySeries(IReadOnlyDictionary<int, decimal> buckets) =>
        Enumerable.Range(0, 24)
            .Select(hour => new ConsumptionPointDto(
                hour.ToString("00", CultureInfo.InvariantCulture) + ":00",
                buckets.GetValueOrDefault(hour, 0m)))
            .ToList();

    private static IReadOnlyList<ConsumptionPointDto> BuildWeekSeries(
        DateOnly from,
        IReadOnlyDictionary<DateOnly, decimal> byDate) =>
        Enumerable.Range(0, 7)
            .Select(offset => from.AddDays(offset))
            .Select(date => new ConsumptionPointDto(
                date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                byDate.GetValueOrDefault(date, 0m)))
            .ToList();

    private static IReadOnlyList<ConsumptionPointDto> BuildMonthSeries(
        DateOnly today,
        IReadOnlyDictionary<int, decimal> buckets)
    {
        var weekCount = ((DateTime.DaysInMonth(today.Year, today.Month) - 1) / 7) + 1;
        return Enumerable.Range(1, weekCount)
            .Select(week => new ConsumptionPointDto(
                "Week " + week.ToString(CultureInfo.InvariantCulture),
                buckets.GetValueOrDefault(week, 0m)))
            .ToList();
    }

    private static IReadOnlyList<ConsumptionPointDto> BuildYearSeries(IReadOnlyDictionary<int, decimal> buckets) =>
        Enumerable.Range(1, 12)
            .Select(month => new ConsumptionPointDto(
                CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(month),
                buckets.GetValueOrDefault(month, 0m)))
            .ToList();

    private sealed class ConsumptionUsageRow
    {
        public DateTimeOffset Timestamp { get; init; }
        public decimal ConsumptionKwh { get; init; }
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
