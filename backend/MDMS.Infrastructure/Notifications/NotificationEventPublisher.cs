using MDMS.Application.Notifications;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Notifications;

public sealed class NotificationEventPublisher(ApplicationDbContext db, TimeProvider clock) : INotificationEventPublisher
{
    public async Task PublishAsync(
        Guid userId,
        NotificationType type,
        string subject,
        string content,
        CancellationToken cancellationToken = default)
    {
        var recipient = await db.DomainUsers.AsNoTracking()
            .Where(user => user.Id == userId && user.IsActive)
            .Select(user => new { user.Email, user.EmailNotificationsEnabled, user.SmsNotificationsEnabled })
            .SingleOrDefaultAsync(cancellationToken);
        if (recipient is null) return;

        var preference = await db.UserNotificationPreferences.AsNoTracking()
            .Where(item => item.UserId == userId && item.Type == type)
            .Select(item => (bool?)item.IsEnabled)
            .SingleOrDefaultAsync(cancellationToken);
        if (!(preference ?? true)) return;

        var now = clock.GetUtcNow();
        db.Notifications.Add(new Notification
        {
            UserId = userId,
            Type = type,
            Channel = NotificationChannel.InApp,
            Message = content,
            IsRead = false,
            IsSent = true,
            CreatedAt = now
        });
        if (recipient.EmailNotificationsEnabled)
        {
            db.NotificationDeliveries.Add(new NotificationDelivery
            {
                UserId = userId,
                Type = type,
                Channel = NotificationChannel.Email,
                Subject = subject,
                Content = content,
                CreatedAt = now
            });
        }
        if (recipient.SmsNotificationsEnabled)
        {
            db.NotificationDeliveries.Add(new NotificationDelivery
            {
                UserId = userId,
                Type = type,
                Channel = NotificationChannel.Sms,
                Subject = subject,
                Content = content,
                CreatedAt = now
            });
        }
    }
}
