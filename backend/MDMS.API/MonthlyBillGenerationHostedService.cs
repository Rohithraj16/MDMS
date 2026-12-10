using MDMS.Application.Bills;

namespace MDMS.API;

/// <summary>Checks on startup and every five minutes, generating the current bill on day one.</summary>
public sealed class MonthlyBillGenerationHostedService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<MonthlyBillGenerationHostedService> logger) : BackgroundService
{
    private DateOnly? _lastAttemptedMonth;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5), timeProvider);
        do
        {
            var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
            if (today.Day == 1)
            {
                var month = new DateOnly(today.Year, today.Month, 1);
                if (_lastAttemptedMonth != month)
                {
                    _lastAttemptedMonth = month;
                    try
                    {
                        await using var scope = scopeFactory.CreateAsyncScope();
                        var generator = scope.ServiceProvider.GetRequiredService<IBillGenerationService>();
                        var result = await generator.GenerateAsync(month, cancellationToken: stoppingToken);
                        logger.LogInformation(
                            "Generated {GeneratedCount} bills for {BillingMonth}; {ExistingCount} already existed and {SkippedCount} meters were skipped.",
                            result.GeneratedCount, month, result.ExistingCount, result.SkippedMeters.Count);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception exception)
                    {
                        logger.LogError(exception, "Monthly bill generation failed for {BillingMonth}.", month);
                        _lastAttemptedMonth = null;
                    }
                }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
