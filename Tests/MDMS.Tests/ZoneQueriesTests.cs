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

public sealed class ZoneQueriesTests
{
    [Fact]
    public async Task GetPagedAsync_FiltersSortsAndProjectsZoneDetailsInSqlite()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var coastalAdmin = NewUser("Coastal Admin", Role.ZoneAdmin);
        var inlandAdmin = NewUser("Inland Admin", Role.ZoneAdmin);
        var inactiveAdmin = NewUser("Inactive Admin", Role.ZoneAdmin);
        dbContext.DomainUsers.AddRange(coastalAdmin, inlandAdmin, inactiveAdmin);
        await dbContext.SaveChangesAsync();
        dbContext.Users.AddRange(new[] { coastalAdmin, inlandAdmin, inactiveAdmin }.Select(user => new ApplicationUser
        {
            Id = user.Id,
            UserName = user.Email,
            NormalizedUserName = user.Email.ToUpperInvariant(),
            Email = user.Email,
            NormalizedEmail = user.Email.ToUpperInvariant(),
            FullName = user.Name,
            IsActive = user.IsActive,
            LockoutEnabled = true
        }));
        await dbContext.SaveChangesAsync();

        var coastalZone = NewZone("Coastal", "South Coast", coastalAdmin.Id, ZoneStatus.Active);
        var inlandZone = NewZone("Inland", "Udupi", inlandAdmin.Id, ZoneStatus.Active);
        var inactiveZone = NewZone("Inactive", "North Coast", inactiveAdmin.Id, ZoneStatus.Inactive);
        dbContext.Zones.AddRange(coastalZone, inlandZone, inactiveZone);
        await dbContext.SaveChangesAsync();

        var coastalCustomer = NewUser("Coastal Customer", Role.EndUser, coastalZone.Id);
        var inlandCustomer = NewUser("Inland Customer", Role.EndUser, inlandZone.Id);
        var inactiveCustomer = NewUser("Inactive Customer", Role.EndUser, inactiveZone.Id);
        dbContext.DomainUsers.AddRange(coastalCustomer, inlandCustomer, inactiveCustomer);
        dbContext.Meters.AddRange(
            NewMeter("COAST-001", coastalCustomer.Id, coastalZone.Id),
            NewMeter("COAST-002", coastalCustomer.Id, coastalZone.Id),
            NewMeter("INLAND-001", inlandCustomer.Id, inlandZone.Id),
            NewMeter("INACTIVE-001", inactiveCustomer.Id, inactiveZone.Id));
        await dbContext.SaveChangesAsync();

        var queries = new ZoneQueries(dbContext, new TestCurrentUser(Role.Enterprise));
        var searchResult = await queries.GetPagedAsync(
            new PagedQuery
            {
                Search = "Coast",
                SortBy = "totalMeters",
                SortDir = "desc",
                Page = 0,
                PageSize = 1000
            },
            ZoneStatus.Active);

        var coastal = Assert.Single(searchResult.Items);
        Assert.Equal(1, searchResult.TotalCount);
        Assert.Equal(1, searchResult.Page);
        Assert.Equal(100, searchResult.PageSize);
        Assert.Equal(coastalZone.Id, coastal.Id);
        Assert.Equal("Coastal Admin", coastal.AdminName);
        Assert.Equal(2, coastal.TotalMeters);
        Assert.Equal(ZoneStatus.Active, coastal.Status);

        var sortedResult = await queries.GetPagedAsync(new PagedQuery
        {
            SortBy = "totalMeters",
            SortDir = "desc",
            PageSize = 1
        });
        Assert.Equal(3, sortedResult.TotalCount);
        Assert.Equal("Coastal", Assert.Single(sortedResult.Items).Name);

        var adminSearchResult = await queries.GetPagedAsync(new PagedQuery
        {
            Search = "inland admin"
        });
        var matchedByAdmin = Assert.Single(adminSearchResult.Items);
        Assert.Equal(inlandZone.Id, matchedByAdmin.Id);
        Assert.Equal(12.9141m, matchedByAdmin.Latitude);
        Assert.Equal(74.8560m, matchedByAdmin.Longitude);

        var byId = await queries.GetByIdAsync(coastalZone.Id);
        Assert.NotNull(byId);
        Assert.Equal("Coastal Admin", byId.AdminName);
        Assert.Equal(2, byId.TotalMeters);

        var zoneAdminQueries = new ZoneQueries(
            dbContext,
            new TestCurrentUser(Role.ZoneAdmin, coastalAdmin.Id, coastalZone.Id));
        var zoneAdminZones = await zoneAdminQueries.GetPagedAsync(new PagedQuery());
        Assert.Equal(1, zoneAdminZones.TotalCount);
        Assert.Equal(coastalZone.Id, Assert.Single(zoneAdminZones.Items).Id);
    }

    private static User NewUser(string name, Role role, Guid? zoneId = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Email = $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = "+910000000000",
        Role = role,
        ZoneId = zoneId,
        IsActive = true
    };

    private static Zone NewZone(string name, string location, Guid adminUserId, ZoneStatus status) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Location = location,
        Pincode = "575001",
        Latitude = 12.9141m,
        Longitude = 74.8560m,
        Description = null,
        AdminUserId = adminUserId,
        Status = status
    };

    private static Meter NewMeter(string number, Guid ownerUserId, Guid zoneId) => new()
    {
        Id = Guid.NewGuid(),
        MeterNumber = number,
        OwnerUserId = ownerUserId,
        ZoneId = zoneId,
        Status = MeterStatus.Active,
        LastReading = 0,
        InstalledDate = DateTimeOffset.UnixEpoch,
        TariffCategory = TariffCategory.Residential
    };
}
