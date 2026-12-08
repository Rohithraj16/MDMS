using MDMS.Application.Access;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Authorization;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class ResourceAccessServiceTests
{
    [Fact]
    public async Task ZoneAdminCanOnlyAccessResourcesInClaimedZone()
    {
        var fixture = await AccessFixture.CreateAsync();
        await using var dbContext = fixture.DbContext;
        var service = new ResourceAccessService(
            dbContext,
            new TestCurrentUser(Role.ZoneAdmin, Guid.NewGuid(), fixture.FirstZone.Id));

        Assert.Equal(ResourceAccessResult.Allowed,
            await service.CheckZoneAsync(fixture.FirstZone.Id));
        Assert.Equal(ResourceAccessResult.Forbidden,
            await service.CheckZoneAsync(fixture.SecondZone.Id));
        Assert.Equal(ResourceAccessResult.Allowed,
            await service.CheckCustomerAsync(fixture.FirstCustomer.Id));
        Assert.Equal(ResourceAccessResult.Forbidden,
            await service.CheckCustomerAsync(fixture.SecondCustomer.Id));
        Assert.Equal(ResourceAccessResult.Allowed,
            await service.CheckUserAsync(fixture.FirstCustomer.Id));
        Assert.Equal(ResourceAccessResult.Forbidden,
            await service.CheckUserAsync(fixture.SecondCustomer.Id));
        Assert.Equal(ResourceAccessResult.Allowed,
            await service.CheckMeterAsync(fixture.FirstMeter.Id));
        Assert.Equal(ResourceAccessResult.Forbidden,
            await service.CheckMeterAsync(fixture.SecondMeter.Id));
    }

    [Fact]
    public async Task EndUserCanOnlyAccessTheirOwnCustomerAndMeters()
    {
        var fixture = await AccessFixture.CreateAsync();
        await using var dbContext = fixture.DbContext;
        var service = new ResourceAccessService(
            dbContext,
            new TestCurrentUser(Role.EndUser, fixture.FirstCustomer.Id));

        Assert.Equal(ResourceAccessResult.Allowed,
            await service.CheckCustomerAsync(fixture.FirstCustomer.Id));
        Assert.Equal(ResourceAccessResult.Forbidden,
            await service.CheckCustomerAsync(fixture.SecondCustomer.Id));
        Assert.Equal(ResourceAccessResult.Allowed,
            await service.CheckMeterAsync(fixture.FirstMeter.Id));
        Assert.Equal(ResourceAccessResult.Forbidden,
            await service.CheckMeterAsync(fixture.SecondMeter.Id));
    }

    [Fact]
    public async Task MissingResourcesAreReportedAsNotFound()
    {
        var fixture = await AccessFixture.CreateAsync();
        await using var dbContext = fixture.DbContext;
        var service = new ResourceAccessService(
            dbContext,
            new TestCurrentUser(Role.Enterprise));
        var missingId = Guid.NewGuid();

        Assert.Equal(ResourceAccessResult.NotFound, await service.CheckZoneAsync(missingId));
        Assert.Equal(ResourceAccessResult.NotFound, await service.CheckUserAsync(missingId));
        Assert.Equal(ResourceAccessResult.NotFound, await service.CheckCustomerAsync(missingId));
        Assert.Equal(ResourceAccessResult.NotFound, await service.CheckMeterAsync(missingId));
    }

    private sealed class AccessFixture
    {
        private AccessFixture(
            ApplicationDbContext dbContext,
            Zone firstZone,
            Zone secondZone,
            User firstCustomer,
            User secondCustomer,
            Meter firstMeter,
            Meter secondMeter)
        {
            DbContext = dbContext;
            FirstZone = firstZone;
            SecondZone = secondZone;
            FirstCustomer = firstCustomer;
            SecondCustomer = secondCustomer;
            FirstMeter = firstMeter;
            SecondMeter = secondMeter;
        }

        public ApplicationDbContext DbContext { get; }
        public Zone FirstZone { get; }
        public Zone SecondZone { get; }
        public User FirstCustomer { get; }
        public User SecondCustomer { get; }
        public Meter FirstMeter { get; }
        public Meter SecondMeter { get; }

        public static async Task<AccessFixture> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var dbContext = new ApplicationDbContext(options);

            var firstAdmin = new User { Role = Role.ZoneAdmin };
            var secondAdmin = new User { Role = Role.ZoneAdmin };
            var firstZone = new Zone { Name = "First", AdminUserId = firstAdmin.Id };
            var secondZone = new Zone { Name = "Second", AdminUserId = secondAdmin.Id };
            firstAdmin.ZoneId = firstZone.Id;
            secondAdmin.ZoneId = secondZone.Id;

            var firstCustomer = new User { Role = Role.EndUser, ZoneId = firstZone.Id };
            var secondCustomer = new User { Role = Role.EndUser, ZoneId = secondZone.Id };
            var firstMeter = new Meter
            {
                OwnerUserId = firstCustomer.Id,
                ZoneId = firstZone.Id,
                MeterNumber = "M-1"
            };
            var secondMeter = new Meter
            {
                OwnerUserId = secondCustomer.Id,
                ZoneId = secondZone.Id,
                MeterNumber = "M-2"
            };

            dbContext.DomainUsers.AddRange(firstAdmin, secondAdmin, firstCustomer, secondCustomer);
            var endUserRole = new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = "EndUser", NormalizedName = "ENDUSER" };
            var zoneAdminRole = new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = "ZoneAdmin", NormalizedName = "ZONEADMIN" };
            dbContext.Roles.AddRange(endUserRole, zoneAdminRole);
            dbContext.Users.AddRange(
                new ApplicationUser { Id = firstAdmin.Id, FullName = "Admin A", ZoneId = firstZone.Id },
                new ApplicationUser { Id = secondAdmin.Id, FullName = "Admin B", ZoneId = secondZone.Id },
                new ApplicationUser { Id = firstCustomer.Id, FullName = "Customer A", ZoneId = firstZone.Id },
                new ApplicationUser { Id = secondCustomer.Id, FullName = "Customer B", ZoneId = secondZone.Id });
            dbContext.UserRoles.AddRange(
                new IdentityUserRole<Guid> { UserId = firstAdmin.Id, RoleId = zoneAdminRole.Id },
                new IdentityUserRole<Guid> { UserId = secondAdmin.Id, RoleId = zoneAdminRole.Id },
                new IdentityUserRole<Guid> { UserId = firstCustomer.Id, RoleId = endUserRole.Id },
                new IdentityUserRole<Guid> { UserId = secondCustomer.Id, RoleId = endUserRole.Id });
            dbContext.Zones.AddRange(firstZone, secondZone);
            dbContext.Meters.AddRange(firstMeter, secondMeter);
            await dbContext.SaveChangesAsync();

            return new AccessFixture(
                dbContext,
                firstZone,
                secondZone,
                firstCustomer,
                secondCustomer,
                firstMeter,
                secondMeter);
        }
    }
}
