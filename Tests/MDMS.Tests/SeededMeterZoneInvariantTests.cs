using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using MDMS.Infrastructure.Persistence.Seed;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MDMS.Tests;

public sealed class SeededMeterZoneInvariantTests
{
    [Fact]
    public async Task SeededMetersUseTheirOwnersZone()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddDataProtection();
        serviceCollection.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
        serviceCollection.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        await using var services = serviceCollection.BuildServiceProvider();

        await using (var setupScope = services.CreateAsyncScope())
        {
            var dbContext = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await dbContext.Database.EnsureCreatedAsync();
        }

        await DataSeeder.SeedAsync(services);
        await using (var firstSeedScope = services.CreateAsyncScope())
        {
            var firstSeedContext = firstSeedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(2, await firstSeedContext.Zones.CountAsync());
            Assert.Equal(
                4,
                await firstSeedContext.DomainUsers.CountAsync(
                    user => user.Role == MDMS.Domain.Enums.Role.EndUser));
            Assert.All(
                await firstSeedContext.Zones.ToListAsync(),
                zone => Assert.NotNull(zone.Latitude));
            Assert.All(
                await firstSeedContext.Zones.ToListAsync(),
                zone => Assert.NotNull(zone.Longitude));
        }

        int firstMeterCount;
        await using (var firstCountScope = services.CreateAsyncScope())
        {
            var firstCountContext = firstCountScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            firstMeterCount = await firstCountContext.Meters.CountAsync();
        }
        await DataSeeder.SeedAsync(services);

        await using var verificationScope = services.CreateAsyncScope();
        var resultContext = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var meters = await resultContext.Meters
            .Select(meter => new
            {
                MeterZoneId = meter.ZoneId,
                OwnerZoneId = resultContext.Users.Where(user => user.Id == meter.OwnerUserId)
                    .Select(user => user.ZoneId).FirstOrDefault()
            })
            .ToListAsync();

        Assert.NotEmpty(meters);
        Assert.All(meters, meter => Assert.Equal(meter.OwnerZoneId, (Guid?)meter.MeterZoneId));
        Assert.Equal(2, await resultContext.Zones.CountAsync());
        Assert.Equal(firstMeterCount, await resultContext.Meters.CountAsync());
    }
}
