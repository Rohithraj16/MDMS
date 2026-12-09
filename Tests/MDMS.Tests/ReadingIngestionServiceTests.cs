using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Readings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class ReadingIngestionServiceTests
{
    [Fact]
    public async Task AddAsync_EvaluatesThresholdAndDoesNotDuplicateOpenRuleAlerts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var (customer, zone, meter) = await SeedMeterAsync(db);
        db.ZoneSettings.AddRange(
            Setting(zone.Id, "HighConsumptionThreshold", "100"),
            Setting(zone.Id, "LowConsumptionThresholdKwh", "0"));
        db.MeterReadings.Add(new MeterReading
        {
            MeterId = meter.Id,
            Value = 1000,
            Timestamp = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero),
            Source = MeterReadingSource.Automatic
        });
        await db.SaveChangesAsync();
        var service = new ReadingIngestionService(db,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)));

        var first = await service.AddAsync(meter.Id, 1005,
            new DateTimeOffset(2026, 12, 7, 11, 0, 0, TimeSpan.Zero), null);
        var second = await service.AddAsync(meter.Id, 1010,
            new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero), null);

        Assert.Single(first.AlertsCreated);
        Assert.Empty(second.AlertsCreated);
        Assert.Equal(AlertType.HighConsumption, (await db.Alerts.SingleAsync()).Type);
        Assert.Single(await db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task AddAsync_RejectsDecreasingCumulativeReadings()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var (_, _, meter) = await SeedMeterAsync(db);
        db.MeterReadings.Add(new MeterReading
        {
            MeterId = meter.Id,
            Value = 100,
            Timestamp = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero),
            Source = MeterReadingSource.Automatic
        });
        await db.SaveChangesAsync();
        var service = new ReadingIngestionService(db, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidPagedQueryException>(() => service.AddAsync(
            meter.Id, 99, new DateTimeOffset(2026, 12, 7, 11, 0, 0, TimeSpan.Zero), null));
        Assert.Single(await db.MeterReadings.ToListAsync());
    }

    [Fact]
    public async Task CheckInactiveMetersAsync_CreatesInactiveAlertForMetersWithoutReadings()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        await SeedMeterAsync(db);
        var service = new ReadingIngestionService(db,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)));

        var created = await service.CheckInactiveMetersAsync();
        var repeated = await service.CheckInactiveMetersAsync();

        Assert.Equal(1, created);
        Assert.Equal(0, repeated);
        Assert.Equal(AlertType.InactiveMeter, (await db.Alerts.SingleAsync()).Type);
    }

    private static async Task<(User Customer, Zone Zone, Meter Meter)> SeedMeterAsync(ApplicationDbContext db)
    {
        var zone = new Zone { Name = "Reading Zone", Location = "Test" };
        var customer = new User
        {
            Name = "Reading Customer",
            Email = $"{Guid.NewGuid():N}@test.local",
            PasswordHash = "test-hash",
            Phone = "+910000000000",
            Role = Role.EndUser,
            ZoneId = zone.Id
        };
        var meter = new Meter
        {
            MeterNumber = $"READ-{Guid.NewGuid():N}",
            OwnerUserId = customer.Id,
            ZoneId = zone.Id,
            InstalledDate = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
            LastReading = 1000
        };
        db.DomainUsers.Add(customer);
        db.Zones.Add(zone);
        db.Meters.Add(meter);
        await db.SaveChangesAsync();
        return (customer, zone, meter);
    }

    private static ZoneSettings Setting(Guid zoneId, string key, string value) => new()
    {
        ZoneId = zoneId,
        Key = key,
        Value = value
    };

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
