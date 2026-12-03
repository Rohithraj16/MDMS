using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class MeterQueriesTests
{
    [Fact]
    public async Task GetPagedAsync_ZoneIdFilterReturnsOnlyMetersInThatZone()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var admin = NewUser("Admin", Role.ZoneAdmin);
        dbContext.Users.Add(admin);
        await dbContext.SaveChangesAsync();
        var targetZone = NewZone("Target", admin.Id);
        var otherZone = NewZone("Other", admin.Id);
        dbContext.Zones.AddRange(targetZone, otherZone);
        await dbContext.SaveChangesAsync();
        var targetOwner = NewUser("Target Owner", Role.EndUser, targetZone.Id);
        var otherOwner = NewUser("Other Owner", Role.EndUser, otherZone.Id);
        dbContext.Users.AddRange(targetOwner, otherOwner);
        dbContext.Meters.AddRange(NewMeter("TARGET-1", targetOwner.Id, targetZone.Id),
            NewMeter("TARGET-2", targetOwner.Id, targetZone.Id), NewMeter("OTHER-1", otherOwner.Id, otherZone.Id));
        await dbContext.SaveChangesAsync();

        var result = await new MeterQueries(dbContext).GetPagedAsync(new PagedQuery(), zoneId: targetZone.Id);

        Assert.Equal(2, result.TotalCount);
        Assert.All(result.Items, meter => Assert.Equal(targetZone.Id, meter.ZoneId));
        Assert.Equal(new[] { "TARGET-1", "TARGET-2" }, result.Items.Select(meter => meter.MeterNumber));
    }

    private static User NewUser(string name, Role role, Guid? zoneId = null) => new()
    {
        Id = Guid.NewGuid(), Name = name, Email = $"{Guid.NewGuid():N}@test.local", PasswordHash = "test-hash",
        Phone = "+910000000000", Role = role, ZoneId = zoneId, IsActive = true
    };

    private static Zone NewZone(string name, Guid adminId) => new()
    {
        Id = Guid.NewGuid(), Name = name, Location = "Test", Pincode = "575001", AdminUserId = adminId, Status = ZoneStatus.Active
    };

    private static Meter NewMeter(string number, Guid ownerId, Guid zoneId) => new()
    {
        Id = Guid.NewGuid(), MeterNumber = number, OwnerUserId = ownerId, ZoneId = zoneId, Status = MeterStatus.Active,
        LastReading = 0, InstalledDate = DateTimeOffset.UnixEpoch, TariffCategory = TariffCategory.Residential
    };
}
