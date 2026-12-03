using MDMS.Infrastructure.Persistence.Seed;
using Microsoft.Extensions.Hosting;

namespace MDMS.API;

internal sealed class DevelopmentDataSeederHostedService(IServiceProvider services) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await DataSeeder.SeedAsync(services, cancellationToken);
        await AuthenticationSeeder.SeedAsync(services, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
