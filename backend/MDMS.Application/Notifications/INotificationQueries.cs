using MDMS.Application.Common;

namespace MDMS.Application.Notifications;

public interface INotificationQueries
{
    Task<PagedResult<NotificationDto>?> GetPagedAsync(
        Guid userId,
        PagedQuery query,
        bool? isRead = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NotificationDto>?> GetLatestAsync(
        Guid userId,
        int count = 5,
        CancellationToken cancellationToken = default);

    Task<int?> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<NotificationMarkReadResult> MarkAsReadAsync(
        Guid notificationId,
        Guid currentUserId,
        CancellationToken cancellationToken = default);

    Task<int> MarkAllAsReadAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default);
}

public enum NotificationMarkReadStatus
{
    Success,
    NotFound,
    Forbidden
}

public sealed record NotificationMarkReadResult(
    NotificationMarkReadStatus Status,
    NotificationDto? Notification = null);
