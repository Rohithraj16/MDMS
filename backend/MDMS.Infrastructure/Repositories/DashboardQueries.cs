using System.Globalization;
using MDMS.Application.Access;
using MDMS.Application.Dashboards;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class DashboardQueries(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IDashboardQueries
{
    public async Task<EndUserDashboardDto?> GetEndUserAsync(
        Guid userId,
        DashboardRange range,
        CancellationToken cancellationToken = default)
    {
        var userName = await dbContext.Users.AsNoTracking()
            .Where(user => user.Id == userId && user.Role == Role.EndUser)
            .Select(user => user.Name)
            .SingleOrDefaultAsync(cancellationToken);
        if (userName is null)
            return null;

        var meters = await dbContext.Meters.AsNoTracking()
            .Where(meter => meter.OwnerUserId == userId)
            .Select(meter => new { meter.Id, meter.Status })
            .ToListAsync(cancellationToken);
        var meterIds = meters.Select(meter => meter.Id).ToArray();
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var (startDate, endDateExclusive) = GetRange(today, range);
        var consumption = await GetConsumptionAsync(
            meterIds,
            startDate,
            endDateExclusive,
            range,
            cancellationToken);

        var currentMonth = new DateOnly(today.Year, today.Month, 1);
        var currentBill = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == userId && bill.BillingMonth == currentMonth)
            .Select(bill => (decimal?)bill.Amount)
            .SingleOrDefaultAsync(cancellationToken) ?? 0m;
        var unreadAlerts = await dbContext.Notifications.AsNoTracking()
            .CountAsync(notification =>
                notification.UserId == userId &&
                notification.Type == NotificationType.MeterAlert &&
                !notification.IsRead,
                cancellationToken);

        return new EndUserDashboardDto(
            userName,
            consumption.Points.Sum(point => point.Value),
            currentBill,
            meters.Count(meter => meter.Status == MeterStatus.Active),
            unreadAlerts,
            consumption.Points);
    }

    public async Task<ZoneDashboardDto?> GetZoneAsync(
        Guid zoneId,
        ZoneDashboardPeriod period,
        CancellationToken cancellationToken = default)
    {
        var zone = await dbContext.Zones.AsNoTracking()
            .ApplyAccessScope(currentUser, item => (Guid?)item.Id, _ => (Guid?)null)
            .Where(item => item.Id == zoneId)
            .Select(item => new { item.Id, item.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (zone is null)
            return null;

        var meters = await dbContext.Meters.AsNoTracking()
            .Where(meter => meter.ZoneId == zoneId)
            .Select(meter => new { meter.Id, meter.Status })
            .ToListAsync(cancellationToken);
        var meterIds = meters.Select(meter => meter.Id).ToArray();
        var pendingAlerts = await dbContext.Alerts.AsNoTracking()
            .CountAsync(alert => alert.ZoneId == zoneId && alert.Status == AlertStatus.Open, cancellationToken);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var range = period == ZoneDashboardPeriod.Weekly
            ? DashboardRange.Week
            : DashboardRange.Month;
        var (startDate, endDateExclusive) = GetRange(today, range);
        var consumption = await GetConsumptionAsync(
            meterIds,
            startDate,
            endDateExclusive,
            range,
            cancellationToken);
        var activeMeters = meters.Count(meter => meter.Status == MeterStatus.Active);
        var elapsedDays = Math.Max(1, endDateExclusive.DayNumber - startDate.DayNumber);
        var averageDailyUsage = activeMeters == 0
            ? 0m
            : consumption.Points.Sum(point => point.Value) / activeMeters / elapsedDays;

        return new ZoneDashboardDto(
            zone.Id,
            zone.Name,
            activeMeters,
            averageDailyUsage,
            pendingAlerts,
            period.ToString().ToLowerInvariant(),
            consumption.DataThrough,
            consumption.Points
                .Select(point => new ZoneConsumptionPointDto(point.Label, point.Value))
                .ToArray());
    }

    private async Task<ConsumptionResult> GetConsumptionAsync(
        Guid[] meterIds,
        DateOnly startDate,
        DateOnly endDateExclusive,
        DashboardRange range,
        CancellationToken cancellationToken)
    {
        if (meterIds.Length == 0)
            return new ConsumptionResult([], null);

        var readingsBeforeRange = BeforeDate(
            dbContext.MeterReadings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId)),
            startDate);
        var baselines = await readingsBeforeRange
            .GroupBy(reading => reading.MeterId)
            .Select(group => new
            {
                MeterId = group.Key,
                Value = group.Max(reading => reading.Value)
            })
            .ToDictionaryAsync(item => item.MeterId, item => item.Value, cancellationToken);

        var readings = BeforeDate(
            OnOrAfterDate(
                dbContext.MeterReadings.AsNoTracking()
                    .Where(reading => meterIds.Contains(reading.MeterId)),
                startDate),
            endDateExclusive);
        List<ReadingBucket> buckets;
        if (range == DashboardRange.Day)
        {
            var hourly = await readings
                .GroupBy(reading => new
                {
                    reading.MeterId,
                    reading.Timestamp.Year,
                    reading.Timestamp.Month,
                    reading.Timestamp.Day,
                    reading.Timestamp.Hour
                })
                .Select(group => new
                {
                    group.Key.MeterId,
                    group.Key.Year,
                    group.Key.Month,
                    group.Key.Day,
                    group.Key.Hour,
                    Value = group.Max(reading => reading.Value)
                })
                .ToListAsync(cancellationToken);
            buckets = hourly.Select(item => new ReadingBucket(
                item.MeterId,
                new DateTimeOffset(item.Year, item.Month, item.Day, item.Hour, 0, 0, TimeSpan.Zero),
                item.Value)).ToList();
        }
        else
        {
            var daily = await readings
                .GroupBy(reading => new
                {
                    reading.MeterId,
                    reading.Timestamp.Year,
                    reading.Timestamp.Month,
                    reading.Timestamp.Day
                })
                .Select(group => new
                {
                    group.Key.MeterId,
                    group.Key.Year,
                    group.Key.Month,
                    group.Key.Day,
                    Value = group.Max(reading => reading.Value)
                })
                .ToListAsync(cancellationToken);
            buckets = daily.Select(item => new ReadingBucket(
                item.MeterId,
                new DateTimeOffset(item.Year, item.Month, item.Day, 0, 0, 0, TimeSpan.Zero),
                item.Value)).ToList();
        }

        var consumptionByBucket = new SortedDictionary<DateTimeOffset, decimal>();
        foreach (var meterReadings in buckets.GroupBy(bucket => bucket.MeterId))
        {
            decimal? previousValue = baselines.TryGetValue(meterReadings.Key, out var baseline)
                ? baseline
                : null;
            foreach (var reading in meterReadings.OrderBy(bucket => bucket.Timestamp))
            {
                if (previousValue.HasValue)
                {
                    var difference = reading.Value - previousValue.Value;
                    if (difference < 0)
                    {
                        throw new InvalidOperationException(
                            $"Meter '{reading.MeterId}' has a decreasing cumulative reading.");
                    }

                    consumptionByBucket[reading.Timestamp] =
                        consumptionByBucket.GetValueOrDefault(reading.Timestamp) + difference;
                }

                previousValue = reading.Value;
            }
        }

        var points = consumptionByBucket
            .GroupBy(point => FormatLabel(point.Key, range))
            .OrderBy(group => group.Min(point => point.Key))
            .Select(group => new DashboardConsumptionPointDto(
                group.Key,
                group.Sum(point => point.Value)))
            .ToArray();
        DateOnly? dataThrough = buckets.Count == 0
            ? null
            : DateOnly.FromDateTime(buckets.Max(bucket => bucket.Timestamp).UtcDateTime);
        return new ConsumptionResult(points, dataThrough);
    }

    private static (DateOnly Start, DateOnly EndExclusive) GetRange(DateOnly today, DashboardRange range)
    {
        var start = range switch
        {
            DashboardRange.Day => today,
            DashboardRange.Week => today.AddDays(-6),
            DashboardRange.Month => new DateOnly(today.Year, today.Month, 1),
            DashboardRange.Year => new DateOnly(today.Year, 1, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(range))
        };
        return (start, today.AddDays(1));
    }

    private static string FormatLabel(DateTimeOffset timestamp, DashboardRange range) => range switch
    {
        DashboardRange.Day => timestamp.ToString("h tt", CultureInfo.InvariantCulture),
        DashboardRange.Week => timestamp.ToString("ddd", CultureInfo.InvariantCulture),
        DashboardRange.Month => $"Week {(timestamp.Day - 1) / 7 + 1}",
        DashboardRange.Year => timestamp.ToString("MMM", CultureInfo.InvariantCulture),
        _ => throw new ArgumentOutOfRangeException(nameof(range))
    };

    private static IQueryable<MeterReading> BeforeDate(
        IQueryable<MeterReading> readings,
        DateOnly date) =>
        readings.Where(reading =>
            reading.Timestamp.Year < date.Year ||
            (reading.Timestamp.Year == date.Year && reading.Timestamp.Month < date.Month) ||
            (reading.Timestamp.Year == date.Year &&
             reading.Timestamp.Month == date.Month &&
             reading.Timestamp.Day < date.Day));

    private static IQueryable<MeterReading> OnOrAfterDate(
        IQueryable<MeterReading> readings,
        DateOnly date) =>
        readings.Where(reading =>
            reading.Timestamp.Year > date.Year ||
            (reading.Timestamp.Year == date.Year && reading.Timestamp.Month > date.Month) ||
            (reading.Timestamp.Year == date.Year &&
             reading.Timestamp.Month == date.Month &&
             reading.Timestamp.Day >= date.Day));

    private sealed record ReadingBucket(Guid MeterId, DateTimeOffset Timestamp, decimal Value);
    private sealed record ConsumptionResult(
        IReadOnlyList<DashboardConsumptionPointDto> Points,
        DateOnly? DataThrough);
}
