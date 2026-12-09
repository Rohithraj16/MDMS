using MDMS.Application.Bills;

namespace MDMS.API;

public sealed class BillLifecycleHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<BillLifecycleHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var lifecycle = scope.ServiceProvider.GetRequiredService<IBillLifecycleService>();
                var result = await lifecycle.ProcessAsync(stoppingToken);
                if (result.OverdueCount + result.DueReminderCount > 0)
                    logger.LogInformation("Bill lifecycle updated {OverdueCount} overdue bills and queued {ReminderCount} due reminders.",
                        result.OverdueCount, result.DueReminderCount);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Scheduled bill lifecycle processing failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
