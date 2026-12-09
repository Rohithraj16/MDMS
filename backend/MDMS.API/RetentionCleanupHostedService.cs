using MDMS.Application.Settings;

namespace MDMS.API;

/// <summary>Runs retention cleanup daily; explicit Enterprise runs are also available from the settings API.</summary>
public sealed class RetentionCleanupHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<RetentionCleanupHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var cleaner = scope.ServiceProvider.GetRequiredService<IRetentionCleanupService>();
                var result = await cleaner.RunAsync(cancellationToken: stoppingToken);
                logger.LogInformation("Retention cleanup removed {Readings} readings, {Notifications} notifications, {Deliveries} deliveries and {AuditEntries} audit entries.",
                    result.MeterReadingsRemoved, result.NotificationsRemoved, result.NotificationDeliveriesRemoved, result.AuditEntriesRemoved);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Retention cleanup failed.");
            }
        }
    }
}
