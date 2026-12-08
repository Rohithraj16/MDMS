using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class MeterQueriesTests
{
    [Fact]
    public async Task Queries_ZoneAdminAndEndUserScopesCannotBeBypassed()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var admin = NewUser("Admin", Role.ZoneAdmin);
        dbContext.DomainUsers.Add(admin);
        await dbContext.SaveChangesAsync();
        var targetZone = NewZone("Target", admin.Id);
        var otherZone = NewZone("Other", admin.Id);
        dbContext.Zones.AddRange(targetZone, otherZone);
        await dbContext.SaveChangesAsync();
        var targetOwner = NewUser("Target Owner", Role.EndUser, targetZone.Id);
        var otherOwner = NewUser("Other Owner", Role.EndUser, otherZone.Id);
        dbContext.DomainUsers.AddRange(targetOwner, otherOwner);
        dbContext.Users.AddRange(new[] { targetOwner, otherOwner }.Select(user => new ApplicationUser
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
        }));
        var otherMeter = NewMeter("OTHER-1", otherOwner.Id, otherZone.Id);
        dbContext.Meters.AddRange(NewMeter("TARGET-1", targetOwner.Id, targetZone.Id),
            NewMeter("TARGET-2", targetOwner.Id, targetZone.Id), otherMeter);
        await dbContext.SaveChangesAsync();

        var zoneAdminQueries = new MeterQueries(
            dbContext,
            new TestCurrentUser(Role.ZoneAdmin, admin.Id, targetZone.Id));
        var result = await zoneAdminQueries.GetPagedAsync(new PagedQuery());

        Assert.Equal(2, result.TotalCount);
        Assert.All(result.Items, meter => Assert.Equal(targetZone.Id, meter.ZoneId));
        Assert.Equal(new[] { "TARGET-1", "TARGET-2" }, result.Items.Select(meter => meter.MeterNumber));
        Assert.Null(await zoneAdminQueries.GetByIdAsync(otherMeter.Id));
        var requestedOtherZone = await zoneAdminQueries.GetPagedAsync(new PagedQuery(), zoneId: otherZone.Id);
        Assert.Empty(requestedOtherZone.Items);
        Assert.Null(await zoneAdminQueries.GetReadingsAsync(otherMeter.Id, null, null, null, 1, 20));

        var endUserQueries = new MeterQueries(
            dbContext,
            new TestCurrentUser(Role.EndUser, targetOwner.Id, targetZone.Id));
        var ownedMeters = await endUserQueries.GetPagedAsync(new PagedQuery());
        Assert.Equal(2, ownedMeters.TotalCount);
        Assert.All(ownedMeters.Items, meter => Assert.Equal("Target Owner", meter.OwnerName));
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
