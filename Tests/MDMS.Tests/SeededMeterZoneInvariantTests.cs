using MDMS.Infrastructure.Persistence;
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
        await using var services = new ServiceCollection()
            .AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection))
            .BuildServiceProvider();

        await using (var setupScope = services.CreateAsyncScope())
        {
            var dbContext = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await dbContext.Database.EnsureCreatedAsync();
        }

        await DataSeeder.SeedAsync(services);

        await using var verificationScope = services.CreateAsyncScope();
        var resultContext = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var meters = await resultContext.Meters
            .Select(meter => new
            {
                MeterZoneId = meter.ZoneId,
                OwnerZoneId = meter.OwnerUser!.ZoneId
            })
            .ToListAsync();

        Assert.NotEmpty(meters);
        Assert.All(meters, meter => Assert.Equal(meter.OwnerZoneId, (Guid?)meter.MeterZoneId));
    }
}
