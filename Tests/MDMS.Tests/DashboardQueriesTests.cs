using MDMS.Application.Dashboards;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class DashboardQueriesTests
{
    [Fact]
    public async Task DashboardQueries_UseSeededReadingsAndRespectUserAndZoneScope()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var zoneAdmin = NewUser("Zone Admin", Role.ZoneAdmin);
        dbContext.Users.Add(zoneAdmin);
        await dbContext.SaveChangesAsync();

        var zone = new Zone
        {
            Name = "Coastal",
            Location = "South Coast",
            Pincode = "575001",
            AdminUserId = zoneAdmin.Id,
            Status = ZoneStatus.Active
        };
        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync();

        zoneAdmin.ZoneId = zone.Id;
        var customer = NewUser("Customer", Role.EndUser, zone.Id);
        dbContext.Users.Add(customer);
        await dbContext.SaveChangesAsync();

        var meter = new Meter
        {
            MeterNumber = "COAST-001",
            OwnerUserId = customer.Id,
            ZoneId = zone.Id,
            Status = MeterStatus.Active,
            LastReading = 170,
            InstalledDate = DateTimeOffset.UnixEpoch,
            TariffCategory = TariffCategory.Residential
        };
        dbContext.Meters.Add(meter);
        dbContext.Bills.Add(new Bill
        {
            CustomerId = customer.Id,
            BillingMonth = new DateOnly(2026, 12, 1),
            Amount = 123.45m,
            DueDate = new DateOnly(2026, 12, 20),
            Status = BillStatus.Pending
        });
        dbContext.Notifications.AddRange(
            new Notification
            {
                UserId = customer.Id,
                Type = NotificationType.MeterAlert,
                Message = "Unread alert",
                CreatedAt = DateTimeOffset.UtcNow
            },
            new Notification
            {
                UserId = customer.Id,
                Type = NotificationType.MeterAlert,
                Message = "Read alert",
                IsRead = true,
                CreatedAt = DateTimeOffset.UtcNow
            });
        await dbContext.SaveChangesAsync();

        var today = new DateOnly(2026, 12, 4);
        var baselineDate = today.AddDays(-7);
        var readings = new List<MeterReading>
        {
            NewReading(meter.Id, baselineDate, 100m)
        };
        for (var day = 0; day < 7; day++)
            readings.Add(NewReading(meter.Id, baselineDate.AddDays(day + 1), 110m + (day * 10m)));
        dbContext.MeterReadings.AddRange(readings);
        dbContext.Alerts.Add(new Alert
        {
            ZoneId = zone.Id,
            MeterId = meter.Id,
            Severity = AlertSeverity.Warning,
            Type = AlertType.HighConsumption,
            Status = AlertStatus.Open,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();

        var now = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        var endUserQueries = new DashboardQueries(
            dbContext,
            new TestCurrentUser(Role.EndUser, customer.Id, zone.Id),
            new FixedTimeProvider(now));
        var endUser = await endUserQueries.GetEndUserAsync(customer.Id, DashboardRange.Week);

        Assert.NotNull(endUser);
        Assert.Equal("Customer", endUser.UserName);
        Assert.Equal(70m, endUser.CurrentConsumption);
        Assert.Equal(123.45m, endUser.CurrentBill);
        Assert.Equal(1, endUser.ActiveMeters);
        Assert.Equal(1, endUser.UnreadAlerts);
        Assert.Equal(7, endUser.Consumption.Count);

        var zoneQueries = new DashboardQueries(
            dbContext,
            new TestCurrentUser(Role.ZoneAdmin, zoneAdmin.Id, zone.Id),
            new FixedTimeProvider(now));
        var zoneDashboard = await zoneQueries.GetZoneAsync(zone.Id, ZoneDashboardPeriod.Weekly);

        Assert.NotNull(zoneDashboard);
        Assert.Equal(zone.Id, zoneDashboard.ZoneId);
        Assert.Equal(1, zoneDashboard.ActiveMeters);
        Assert.Equal(10m, zoneDashboard.AverageDailyUsageKwh);
        Assert.Equal(1, zoneDashboard.PendingAlerts);
        Assert.Equal(7, zoneDashboard.Consumption.Count);
        Assert.Equal(70m, zoneDashboard.Consumption.Sum(point => point.UsageKwh));
        Assert.Equal(new DateOnly(2026, 12, 4), zoneDashboard.DataThrough);

        Assert.Null(await zoneQueries.GetZoneAsync(Guid.NewGuid(), ZoneDashboardPeriod.Weekly));
    }

    private static User NewUser(string name, Role role, Guid? zoneId = null) => new()
    {
        Name = name,
        Email = $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = "+910000000000",
        Role = role,
        ZoneId = zoneId,
        IsActive = true
    };

    private static MeterReading NewReading(Guid meterId, DateOnly date, decimal value) => new()
    {
        MeterId = meterId,
        Value = value,
        Timestamp = new DateTimeOffset(date.ToDateTime(new TimeOnly(23, 59), DateTimeKind.Utc)),
        Source = MeterReadingSource.Automatic
    };

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
