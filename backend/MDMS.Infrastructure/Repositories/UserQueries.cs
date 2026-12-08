using MDMS.Application.Common;
using MDMS.Application.Access;
using MDMS.Application.Users;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class UserQueries(ApplicationDbContext dbContext, ICurrentUser currentUser) : IUserQueries
{
    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    { "name", "email", "role", "zoneName", "status" };

    public async Task<PagedResult<UserListItemDto>> GetPagedAsync(
        PagedQuery query, IReadOnlyCollection<Role>? roles = null, Guid? zoneId = null,
        UserStatus? status = null, CancellationToken cancellationToken = default)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "name" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
            throw new InvalidPagedQueryException("sortBy", "sortBy must be one of: email, name, role, status, zoneName.");
        if (roles?.Any(role => !Enum.IsDefined(role)) == true)
            throw new InvalidPagedQueryException("role", "role contains an unsupported user role.");
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw new InvalidPagedQueryException("status", "status is not a supported user status.");
        var sortDir = string.IsNullOrWhiteSpace(query.SortDir) ? "asc" : query.SortDir.Trim();
        if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase) && !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidPagedQueryException("sortDir", "sortDir must be either 'asc' or 'desc'.");
        if (query.Search is { Length: > 200 })
            throw new InvalidPagedQueryException("search", "search cannot exceed 200 characters.");

        IQueryable<User> users = dbContext.DomainUsers.AsNoTracking()
            .ApplyAccessScope(currentUser, user => user.ZoneId, user => (Guid?)user.Id);
        if (roles is { Count: > 0 }) users = users.Where(user => roles.Contains(user.Role));
        if (zoneId.HasValue) users = users.Where(user => user.ZoneId == zoneId.Value);
        if (status.HasValue) users = users.Where(user => user.IsActive == (status.Value == UserStatus.Active));
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var emailSearch = User.NormalizeEmail(search);
            users = users.Where(user => user.Name.Contains(search) || user.Email.Contains(emailSearch) || user.Phone.Contains(search));
        }

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var ordered = sortBy.ToLowerInvariant() switch
        {
            "name" => descending ? users.OrderByDescending(user => user.Name).ThenBy(user => user.Id) : users.OrderBy(user => user.Name).ThenBy(user => user.Id),
            "email" => descending ? users.OrderByDescending(user => user.Email).ThenBy(user => user.Id) : users.OrderBy(user => user.Email).ThenBy(user => user.Id),
            "role" => descending ? users.OrderByDescending(user => user.Role).ThenBy(user => user.Id) : users.OrderBy(user => user.Role).ThenBy(user => user.Id),
            "zonename" => descending ? users.OrderByDescending(user => user.Zone!.Name).ThenBy(user => user.Id) : users.OrderBy(user => user.Zone!.Name).ThenBy(user => user.Id),
            "status" => descending ? users.OrderBy(user => user.IsActive).ThenBy(user => user.Id) : users.OrderByDescending(user => user.IsActive).ThenBy(user => user.Id),
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };
        var totalCount = await users.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await ordered.Skip(skip).Take(pageSize)
            .Select(user => new UserListItemDto(user.Id, user.Name, user.Email, user.Role,
                user.Zone == null ? null : user.Zone.Name,
                user.IsActive ? UserStatus.Active : UserStatus.Inactive,
                user.IsActive && dbContext.Users.Any(identityUser => identityUser.Id == user.Id && identityUser.PasswordHash == null)))
            .ToListAsync(cancellationToken);
        return new PagedResult<UserListItemDto>(items, totalCount, page, pageSize);
    }

    public async Task<UserStatusSummaryDto> GetStatusSummaryAsync(int year, CancellationToken cancellationToken = default)
    {
        if (year is < 1 or > 9999) throw new InvalidPagedQueryException("year", "year must be between 1 and 9999.");
        var users = dbContext.DomainUsers.AsNoTracking()
            .ApplyAccessScope(currentUser, user => user.ZoneId, user => (Guid?)user.Id);

        if (year < 9999)
        {
            var yearEndExclusive = new DateTimeOffset(year + 1, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var snapshotUsers = users.Where(user => user.CreatedAt < yearEndExclusive);
            var active = await snapshotUsers.CountAsync(
                user => !user.DeactivatedAt.HasValue || user.DeactivatedAt.Value >= yearEndExclusive,
                cancellationToken);
            var deactivated = await snapshotUsers.CountAsync(
                user => user.DeactivatedAt.HasValue && user.DeactivatedAt.Value < yearEndExclusive,
                cancellationToken);
            return new UserStatusSummaryDto(year, active, deactivated);
        }

        var activeAtMax = await users.CountAsync(user => !user.DeactivatedAt.HasValue, cancellationToken);
        var deactivatedAtMax = await users.CountAsync(user => user.DeactivatedAt.HasValue, cancellationToken);
        return new UserStatusSummaryDto(year, activeAtMax, deactivatedAtMax);
    }
}
