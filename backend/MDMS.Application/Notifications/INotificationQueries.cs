using MDMS.Application.Common;

namespace MDMS.Application.Notifications;

public interface INotificationQueries
{
    Task<PagedResult<NotificationDto>?> GetPagedAsync(
        Guid userId,
        PagedQuery query,
        bool? isRead = null,
        CancellationToken cancellationToken = default);

    Task<int?> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken = default);
}
