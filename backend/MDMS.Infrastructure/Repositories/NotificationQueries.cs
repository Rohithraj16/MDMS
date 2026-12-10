using MDMS.Application.Common;
using MDMS.Application.Notifications;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class NotificationQueries(ApplicationDbContext dbContext) : INotificationQueries
{
    public async Task<PagedResult<NotificationDto>?> GetPagedAsync(
        Guid userId,
        PagedQuery query,
        bool? isRead = null,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.DomainUsers.AsNoTracking().AnyAsync(user => user.Id == userId, cancellationToken))
            return null;

        IQueryable<MDMS.Domain.Entities.Notification> notifications = dbContext.Notifications.AsNoTracking()
            .Where(notification => notification.UserId == userId);
        if (isRead.HasValue)
            notifications = notifications.Where(notification => notification.IsRead == isRead.Value);

        var totalCount = await notifications.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await notifications.OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(notification => new NotificationDto(
                notification.Id,
                notification.Type,
                notification.Message,
                notification.IsRead,
                notification.CreatedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<NotificationDto>(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<NotificationDto>?> GetLatestAsync(
        Guid userId,
        int count = 5,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.DomainUsers.AsNoTracking().AnyAsync(user => user.Id == userId, cancellationToken))
            return null;

        var takeCount = Math.Clamp(count, 1, 50);
        return await dbContext.Notifications.AsNoTracking()
            .Where(notification => notification.UserId == userId)
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Take(takeCount)
            .Select(notification => new NotificationDto(
                notification.Id,
                notification.Type,
                notification.Message,
                notification.IsRead,
                notification.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<int?> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!await dbContext.DomainUsers.AsNoTracking().AnyAsync(user => user.Id == userId, cancellationToken))
            return null;

        return await dbContext.Notifications.AsNoTracking()
            .CountAsync(notification => notification.UserId == userId && !notification.IsRead, cancellationToken);
    }

    public async Task<NotificationMarkReadResult> MarkAsReadAsync(
        Guid notificationId,
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var notification = await dbContext.Notifications
            .SingleOrDefaultAsync(item => item.Id == notificationId, cancellationToken);
        if (notification is null)
            return new NotificationMarkReadResult(NotificationMarkReadStatus.NotFound);

        if (notification.UserId != currentUserId)
            return new NotificationMarkReadResult(NotificationMarkReadStatus.Forbidden);

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new NotificationMarkReadResult(
            NotificationMarkReadStatus.Success,
            new NotificationDto(
                notification.Id,
                notification.Type,
                notification.Message,
                notification.IsRead,
                notification.CreatedAt));
    }

    public async Task<int> MarkAllAsReadAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var unread = await dbContext.Notifications
            .Where(notification => notification.UserId == currentUserId && !notification.IsRead)
            .ToListAsync(cancellationToken);
        if (unread.Count == 0)
            return 0;

        foreach (var item in unread)
        {
            item.IsRead = true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return unread.Count;
    }
}
