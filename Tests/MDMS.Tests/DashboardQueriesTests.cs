using MDMS.Application.Dashboards;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using MDMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;
using Xunit.Sdk;

namespace MDMS.Tests;

public sealed class DashboardQueriesTests
{
    [Fact]
    public async Task ConsumptionQuery_ReturnsTwentyFourHourlyAndSevenDailyPoints()
    {
        var connectionString = new ConfigurationBuilder()
            .AddUserSecrets(typeof(global::Program).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build()
            .GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw SkipException.ForSkip("The PostgreSQL test connection is not configured.");

        await using var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync();
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InvalidPassword)
        {
            throw SkipException.ForSkip("The configured PostgreSQL test credentials were rejected.");
        }
        await using var transaction = await connection.BeginTransactionAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.UseTransactionAsync(transaction);

        var zoneAdmin = NewUser("Zone Admin", null);
        dbContext.DomainUsers.Add(zoneAdmin);
        await dbContext.SaveChangesAsync();
        dbContext.Users.Add(NewIdentityUser(zoneAdmin));
        await dbContext.SaveChangesAsync();

        var zone = new Zone
        {
            Name = "Test Zone",
            Location = "Test",
            Pincode = "575001",
            AdminUserId = zoneAdmin.Id,
            Status = ZoneStatus.Active
        };
        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync();

        var customer = NewUser("Test Customer", zone.Id);
        var meter = new Meter
        {
            MeterNumber = "TEST-001",
            OwnerUserId = customer.Id,
            ZoneId = zone.Id,
            Status = MeterStatus.Active,
            InstalledDate = DateTimeOffset.UtcNow,
            TariffCategory = TariffCategory.Residential
        };
        dbContext.DomainUsers.Add(customer);
        dbContext.Users.Add(NewIdentityUser(customer));
        dbContext.Meters.Add(meter);
        await dbContext.SaveChangesAsync();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var value = 100m;
        var readings = new List<MeterReading>
        {
            NewReading(meter.Id, value, At(today.AddDays(-7), 23, 59))
        };
        for (var dayOffset = -6; dayOffset < 0; dayOffset++)
        {
            value += 1m;
            readings.Add(NewReading(meter.Id, value, At(today.AddDays(dayOffset), 23, 59)));
        }

        for (var hour = 0; hour < 24; hour++)
        {
            value += 1m;
            readings.Add(NewReading(meter.Id, value, At(today, hour)));
        }

        dbContext.MeterReadings.AddRange(readings);
        await dbContext.SaveChangesAsync();

        var asOf = At(today, 23, 59, 59);
        var queries = new DashboardQueries(dbContext, new FixedTimeProvider(asOf));
        var hourlyPoints = await queries.GetConsumptionAsync(
            ConsumptionScope.User, customer.Id, ConsumptionRange.Day);
        var dailyPoints = await queries.GetConsumptionAsync(
            ConsumptionScope.User, customer.Id, ConsumptionRange.Week);

        Assert.NotNull(hourlyPoints);
        Assert.Equal(24, hourlyPoints.Count);
        Assert.Equal("00:00", hourlyPoints[0].Label);
        Assert.Equal("23:00", hourlyPoints[23].Label);
        Assert.NotNull(dailyPoints);
        Assert.Equal(7, dailyPoints.Count);

        var endUserDashboard = await queries.GetEndUserAsync(customer.Id);
        Assert.NotNull(endUserDashboard);
        Assert.Equal(24m, endUserDashboard.CurrentConsumptionKwh);

        var zoneDashboard = await queries.GetZoneAsync(zone.Id);
        Assert.NotNull(zoneDashboard);
        Assert.Equal(1, zoneDashboard.ActiveMeterCount);

        var enterpriseDashboard = await queries.GetEnterpriseAsync();
        Assert.Contains(enterpriseDashboard.ConsumptionPerZone, item => item.ZoneId == zone.Id);

        var reportQueries = new ReportQueries(dbContext, new FixedTimeProvider(asOf));
        var zoneTrend = await reportQueries.GetZoneTrendAsync(zone.Id, today.AddDays(-6), today);
        Assert.NotNull(zoneTrend);
        Assert.Equal(7, zoneTrend.DailyUsage.Count);
        Assert.Contains(zoneTrend.MeterSummaries, item => item.MeterId == meter.Id);
        var zoneComparison = await reportQueries.GetZoneComparisonAsync(
            MDMS.Application.Reports.ZoneComparisonPeriod.Week);
        Assert.Contains(zoneComparison, item => item.ZoneId == zone.Id);
    }

    private static User NewUser(string name, Guid? zoneId) => new()
    {
        Name = name,
        Email = $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = $"+91{Random.Shared.Next(100000000, 999999999)}",
        Role = Role.EndUser,
        ZoneId = zoneId,
        IsActive = true
    };

    private static ApplicationUser NewIdentityUser(User user) => new()
    {
        Id = user.Id,
        UserName = user.Email,
        NormalizedUserName = user.Email.ToUpperInvariant(),
        Email = user.Email,
        NormalizedEmail = user.Email.ToUpperInvariant(),
        FullName = user.Name,
        ZoneId = user.ZoneId,
        IsActive = user.IsActive,
        LockoutEnabled = true
    };

    private static MeterReading NewReading(Guid meterId, decimal value, DateTimeOffset timestamp) => new()
    {
        MeterId = meterId,
        Value = value,
        Timestamp = timestamp,
        Source = MeterReadingSource.Automatic
    };

    private static DateTimeOffset At(DateOnly date, int hour, int minute = 0, int second = 0) =>
        new(date.ToDateTime(new TimeOnly(hour, minute, second), DateTimeKind.Utc));

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
