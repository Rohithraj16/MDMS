using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class CustomerQueriesTests
{
    [Fact]
    public async Task GetByIdAsync_ReturnsOnlyMetersOwnedByRequestedCustomer()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var admin = NewUser("Zone Admin", Role.ZoneAdmin);
        dbContext.DomainUsers.Add(admin);
        await dbContext.SaveChangesAsync();
        var zone = new Zone
        {
            Id = Guid.NewGuid(), Name = "North", Location = "Test", Pincode = "575001",
            AdminUserId = admin.Id, Status = ZoneStatus.Active
        };
        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync();

        var customer = NewUser("Mira Customer", Role.EndUser, zone.Id);
        var otherCustomer = NewUser("Other Customer", Role.EndUser, zone.Id);
        dbContext.DomainUsers.AddRange(customer, otherCustomer);
        dbContext.Users.AddRange(new[] { customer, otherCustomer }.Select(user => new ApplicationUser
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
        await dbContext.SaveChangesAsync();
        dbContext.Meters.AddRange(
            NewMeter("MIRA-001", customer.Id, zone.Id),
            NewMeter("MIRA-002", customer.Id, zone.Id),
            NewMeter("OTHER-001", otherCustomer.Id, zone.Id));
        await dbContext.SaveChangesAsync();

        var result = await new CustomerQueries(
            dbContext,
            new TestCurrentUser(Role.Enterprise)).GetByIdAsync(customer.Id);

        Assert.NotNull(result);
        Assert.Equal(2, result.MeterCount);
        Assert.Equal(new[] { "MIRA-001", "MIRA-002" }, result.Meters.Select(meter => meter.MeterNumber));
        Assert.All(result.Meters, meter => Assert.Equal(customer.Name, meter.OwnerName));
    }

    private static User NewUser(string name, Role role, Guid? zoneId = null) => new()
    {
        Id = Guid.NewGuid(), Name = name, Email = $"{Guid.NewGuid():N}@test.local", PasswordHash = "test-hash",
        Phone = "+910000000000", Role = role, ZoneId = zoneId, IsActive = true
    };

    private static Meter NewMeter(string number, Guid ownerId, Guid zoneId) => new()
    {
        Id = Guid.NewGuid(), MeterNumber = number, OwnerUserId = ownerId, ZoneId = zoneId,
        Status = MeterStatus.Active, LastReading = 0, InstalledDate = DateTimeOffset.UnixEpoch,
        TariffCategory = TariffCategory.Residential
    };
}
