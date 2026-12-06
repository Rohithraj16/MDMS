using MDMS.Application.Access;
using MDMS.Application.Alerts;
using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class AlertQueriesTests
{
    [Fact]
    public async Task GetPagedAsync_ZoneFilterReturnsOnlyAlertsFromRequestedZone()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var admin = NewUser("Zone Admin", Role.ZoneAdmin);
        var owner = NewUser("Meter Owner", Role.EndUser);
        dbContext.DomainUsers.AddRange(admin, owner);
        await dbContext.SaveChangesAsync();

        var targetZone = NewZone("Target", admin.Id);
        var otherZone = NewZone("Other", admin.Id);
        dbContext.Zones.AddRange(targetZone, otherZone);
        await dbContext.SaveChangesAsync();

        var targetMeter = NewMeter("TARGET-001", owner.Id, targetZone.Id);
        var otherMeter = NewMeter("OTHER-001", owner.Id, otherZone.Id);
        dbContext.Meters.AddRange(targetMeter, otherMeter);
        await dbContext.SaveChangesAsync();
        dbContext.Alerts.AddRange(
            NewAlert(targetZone.Id, targetMeter.Id),
            NewAlert(otherZone.Id, otherMeter.Id));
        await dbContext.SaveChangesAsync();

        var query = new AlertQueries(dbContext, new TestCurrentUser(Role.Enterprise));
        var result = await query.GetPagedAsync(
            new PagedQuery { SortBy = "zoneName" },
            zoneId: targetZone.Id);

        var alert = Assert.Single(result.Items);
        Assert.Equal(targetZone.Id, alert.ZoneId);
        Assert.Equal(targetMeter.MeterNumber, alert.MeterNumber);
    }

    private static User NewUser(string name, Role role) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Email = $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = "+910000000000",
        Role = role,
        IsActive = true
    };

    private static Zone NewZone(string name, Guid adminId) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Location = "Test",
        Pincode = "575001",
        AdminUserId = adminId,
        Status = ZoneStatus.Active
    };

    private static Meter NewMeter(string number, Guid ownerId, Guid zoneId) => new()
    {
        Id = Guid.NewGuid(),
        MeterNumber = number,
        OwnerUserId = ownerId,
        ZoneId = zoneId,
        Status = MeterStatus.Active,
        LastReading = 0,
        InstalledDate = DateTimeOffset.UnixEpoch,
        TariffCategory = TariffCategory.Residential
    };

    private static Alert NewAlert(Guid zoneId, Guid meterId) => new()
    {
        Id = Guid.NewGuid(),
        ZoneId = zoneId,
        MeterId = meterId,
        Severity = AlertSeverity.Warning,
        Type = AlertType.MeterOffline,
        Status = AlertStatus.Open,
        CreatedAt = DateTimeOffset.UtcNow
    };

    private sealed class TestCurrentUser(Role role) : ICurrentUser
    {
        public Guid? UserId => null;
        public Role? Role => role;
        public Guid? ZoneId => null;
    }
}
