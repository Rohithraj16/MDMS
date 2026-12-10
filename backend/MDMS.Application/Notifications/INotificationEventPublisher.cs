using MDMS.Domain.Enums;

namespace MDMS.Application.Notifications;

public interface INotificationEventPublisher
{
    Task PublishAsync(Guid userId, NotificationType type, string subject, string content, CancellationToken cancellationToken = default);
}
