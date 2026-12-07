using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Seed;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace MDMS.API;

internal sealed class DevelopmentDataSeederHostedService(
    IServiceProvider services,
    IHostEnvironment environment) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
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

        var configuration = services.GetRequiredService<IConfiguration>();
        if (configuration.GetValue<bool>("SeedDevUsers"))
        {
            await DataSeeder.SeedAsync(services, cancellationToken);
            await AuthenticationSeeder.SeedAsync(services, cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
