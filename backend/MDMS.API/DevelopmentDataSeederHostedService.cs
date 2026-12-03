using MDMS.Infrastructure.Persistence.Seed;
using Microsoft.Extensions.Hosting;

namespace MDMS.API;

internal sealed class DevelopmentDataSeederHostedService(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) =>
        DataSeeder.SeedAsync(services, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
