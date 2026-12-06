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

    public async Task<int?> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!await dbContext.DomainUsers.AsNoTracking().AnyAsync(user => user.Id == userId, cancellationToken))
            return null;

        return await dbContext.Notifications.AsNoTracking()
            .CountAsync(notification => notification.UserId == userId && !notification.IsRead, cancellationToken);
    }
}
