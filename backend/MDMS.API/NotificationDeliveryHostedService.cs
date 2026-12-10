using MDMS.Application.Email;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.API;

public sealed class NotificationDeliveryHostedService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<NotificationDeliveryHostedService> logger,
    TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15), clock);
        do
        {
            try
            {
                await DeliverBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Notification delivery processing failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task DeliverBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var pending = await db.NotificationDeliveries.Where(delivery => !delivery.IsSent)
            .OrderBy(delivery => delivery.CreatedAt).Take(50)
            .Include(delivery => delivery.User)
            .ToListAsync(cancellationToken);
        foreach (var delivery in pending)
        {
            if (delivery.Channel == NotificationChannel.Sms)
            {
                // SMS is simulated; this delivery row is the messages collection used by the demo.
                logger.LogInformation("Simulated SMS delivery for notification {NotificationId} to user {UserId}.", delivery.Id, delivery.UserId);
                delivery.IsSent = true;
                delivery.SentAt = clock.GetUtcNow();
            }
            else if (delivery.Channel == NotificationChannel.Email && HasEmailConfiguration())
            {
                try
                {
                    await emailSender.SendEmailAsync(delivery.User!.Email, delivery.Subject,
                        $"<p>{System.Net.WebUtility.HtmlEncode(delivery.Content)}</p>", cancellationToken);
                    delivery.IsSent = true;
                    delivery.SentAt = clock.GetUtcNow();
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Email delivery {DeliveryId} failed and will be retried.", delivery.Id);
                }
            }
        }
        if (pending.Any(delivery => delivery.IsSent))
            await db.SaveChangesAsync(cancellationToken);
    }

    private bool HasEmailConfiguration()
    {
        var section = configuration.GetSection("Email:Smtp");
        return !string.IsNullOrWhiteSpace(section["Host"])
            && !string.IsNullOrWhiteSpace(section["Port"])
            && !string.IsNullOrWhiteSpace(section["Username"])
            && !string.IsNullOrWhiteSpace(section["Password"])
            && !string.IsNullOrWhiteSpace(section["SenderEmail"]);
    }
}
