using MDMS.Application.Bills;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Billing;
using MDMS.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class BillGenerationServiceTests
{
    [Fact]
    public async Task GenerateAsync_CalculatesTariffAndIsIdempotentPerMeterAndMonth()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var customer = NewCustomer();
        var zone = new Zone { Name = "Test Zone", Location = "Test" };
        customer.ZoneId = zone.Id;
        var meter = new Meter
        {
            MeterNumber = "BILL-GEN-001",
            OwnerUserId = customer.Id,
            ZoneId = zone.Id,
            LastReading = 1256,
            InstalledDate = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero)
        };
        db.DomainUsers.Add(customer);
        db.Zones.Add(zone);
        db.Meters.Add(meter);
        db.MeterReadings.AddRange(
            NewReading(meter.Id, 1000, new DateTimeOffset(2025, 12, 31, 23, 0, 0, TimeSpan.Zero)),
            NewReading(meter.Id, 1128, new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero)),
            NewReading(meter.Id, 1256, new DateTimeOffset(2026, 1, 31, 12, 0, 0, TimeSpan.Zero)));
        await db.SaveChangesAsync();
        var service = new BillGenerationService(db,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 31, 23, 0, 0, TimeSpan.Zero)));

        var first = await service.GenerateAsync(new DateOnly(2026, 1, 1));
        var bill = await db.Bills.Include(item => item.Days).SingleAsync();
        var second = await service.GenerateAsync(new DateOnly(2026, 1, 1));

        Assert.Equal(1, first.GeneratedCount);
        Assert.Equal(0, first.ExistingCount);
        Assert.Equal(256m, bill.Days.Sum(day => day.Consumption));
        Assert.Equal(1166m, bill.EnergyCharge);
        Assert.Equal(50m, bill.FixedCharge);
        Assert.Equal(60.8m, bill.Tax);
        Assert.Equal(1276.8m, bill.Amount);
        Assert.Equal(bill.Amount, bill.Days.Sum(day => day.Cost));
        Assert.Equal(new DateOnly(2026, 2, 12), bill.DueDate);
        Assert.Equal(0, second.GeneratedCount);
        Assert.Equal(1, second.ExistingCount);
        Assert.Single(await db.Bills.ToListAsync());
    }

    [Fact]
    public async Task GenerateAsync_UsesCommissioningReadingForMeterInstalledDuringBillingMonth()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var customer = NewCustomer();
        var zone = new Zone { Name = "New Meter Zone", Location = "Test" };
        customer.ZoneId = zone.Id;
        var installedAt = new DateTimeOffset(2026, 1, 8, 10, 0, 0, TimeSpan.Zero);
        var meter = new Meter
        {
            MeterNumber = "BILL-GEN-INSTALLED-IN-MONTH",
            OwnerUserId = customer.Id,
            ZoneId = zone.Id,
            LastReading = 256m,
            InstalledDate = installedAt
        };
        db.DomainUsers.Add(customer);
        db.Zones.Add(zone);
        db.Meters.Add(meter);
        db.MeterReadings.AddRange(
            NewReading(meter.Id, 0m, installedAt),
            NewReading(meter.Id, 256m, installedAt.AddMinutes(1)));
        await db.SaveChangesAsync();
        var service = new BillGenerationService(db,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 31, 23, 0, 0, TimeSpan.Zero)));

        var first = await service.GenerateAsync(new DateOnly(2026, 1, 1));
        var bill = await db.Bills.Include(item => item.Days).SingleAsync();
        var second = await service.GenerateAsync(new DateOnly(2026, 1, 1));

        Assert.Equal(1, first.GeneratedCount);
        Assert.Equal(256m, bill.Days.Sum(day => day.Consumption));
        Assert.Equal(1276.80m, bill.Amount);
        Assert.Equal(new DateOnly(2026, 2, 12), bill.DueDate);
        Assert.Equal(bill.Amount, bill.Days.Sum(day => day.Cost));
        Assert.Single(bill.Days);
        Assert.Equal(0, second.GeneratedCount);
        Assert.Equal(1, second.ExistingCount);
        Assert.Single(await db.Bills.ToListAsync());
    }

    [Fact]
    public async Task GenerateAsync_SkipsMeterWithoutBaselineInsteadOfInventingConsumption()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var customer = NewCustomer();
        var zone = new Zone { Name = "Test Zone", Location = "Test" };
        customer.ZoneId = zone.Id;
        var meter = new Meter
        {
            MeterNumber = "BILL-GEN-002",
            OwnerUserId = customer.Id,
            ZoneId = zone.Id,
            LastReading = 10,
            InstalledDate = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
        };
        db.DomainUsers.Add(customer);
        db.Zones.Add(zone);
        db.Meters.Add(meter);
        db.MeterReadings.Add(NewReading(meter.Id, 10, new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero)));
        await db.SaveChangesAsync();
        var service = new BillGenerationService(db, TimeProvider.System);

        var result = await service.GenerateAsync(new DateOnly(2026, 1, 1));

        Assert.Equal(0, result.GeneratedCount);
        Assert.Contains("baseline", Assert.Single(result.SkippedMeters).Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await db.Bills.ToListAsync());
    }

    private static User NewCustomer() => new()
    {
        Name = "Bill Generation Customer",
        Email = $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = "+910000000000",
        Role = Role.EndUser
    };

    private static MeterReading NewReading(Guid meterId, decimal value, DateTimeOffset timestamp) => new()
    {
        MeterId = meterId,
        Value = value,
        Timestamp = timestamp,
        Source = MeterReadingSource.Automatic
    };

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
