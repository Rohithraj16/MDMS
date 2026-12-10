using MDMS.Application.Meters;

namespace MDMS.API;

public sealed class AlertChecksHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<AlertChecksHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<IReadingIngestionService>();
                var count = await service.CheckInactiveMetersAsync(stoppingToken);
                if (count > 0)
                    logger.LogInformation("Created {AlertCount} inactive meter alerts.", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Scheduled inactive meter alert check failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
