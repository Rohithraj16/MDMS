using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace MDMS.API;

internal sealed class DevelopmentDataSeederHostedService(IServiceProvider services) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using (var scope = services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (!string.Equals(
                    dbContext.Database.GetDbConnection().Database,
                    "MDMS_Development",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Development migrations and seed data are restricted to the MDMS_Development database.");
            }

            await dbContext.Database.MigrateAsync(cancellationToken);
        }

        await DataSeeder.SeedAsync(services, cancellationToken);
        await AuthenticationSeeder.SeedAsync(services, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
