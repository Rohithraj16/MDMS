using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace MDMS.API;

internal sealed class DevelopmentDataSeederHostedService(
    IServiceProvider services,
    IHostEnvironment environment,
    IConfiguration configuration) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
            return;

        if (!string.Equals(configuration["SEED_DEV_USERS"], "true", StringComparison.OrdinalIgnoreCase))
            return;

        await using (var scope = services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var databaseName = dbContext.Database.GetDbConnection().Database;
            if (!string.Equals(databaseName, "mdms_db", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(databaseName, "MDMS_Development", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Development migrations and seed data are restricted to development databases (mdms_db or MDMS_Development).");
            }

            await dbContext.Database.MigrateAsync(cancellationToken);
        }

        await DataSeeder.SeedAsync(services, cancellationToken);
        await AuthenticationSeeder.SeedAsync(services, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
