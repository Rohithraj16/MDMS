using MDMS.Application.Common;
using MDMS.Application.Users;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class UserQueries(ApplicationDbContext dbContext) : IUserQueries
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

        IQueryable<User> users = dbContext.Users.AsNoTracking();
        if (roles is { Count: > 0 }) users = users.Where(user => roles.Contains(user.Role));
        if (zoneId.HasValue) users = users.Where(user => user.ZoneId == zoneId.Value);
        if (status.HasValue) users = users.Where(user => user.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            users = users.Where(user => user.Name.Contains(search) || user.Email.Contains(search) || user.Phone.Contains(search));
        }

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var ordered = sortBy.ToLowerInvariant() switch
        {
            "name" => descending ? users.OrderByDescending(user => user.Name) : users.OrderBy(user => user.Name),
            "email" => descending ? users.OrderByDescending(user => user.Email) : users.OrderBy(user => user.Email),
            "role" => descending ? users.OrderByDescending(user => user.Role) : users.OrderBy(user => user.Role),
            "zonename" => descending ? users.OrderByDescending(user => user.Zone!.Name) : users.OrderBy(user => user.Zone!.Name),
            "status" => descending ? users.OrderByDescending(user => user.Status) : users.OrderBy(user => user.Status),
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };
        var totalCount = await users.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await ordered.Skip(skip).Take(pageSize)
            .Select(user => new UserListItemDto(user.Id, user.Name, user.Email, user.Role,
                user.Zone == null ? null : user.Zone.Name, user.Status))
            .ToListAsync(cancellationToken);
        return new PagedResult<UserListItemDto>(items, totalCount, page, pageSize);
    }

    public async Task<UserStatusSummaryDto> GetStatusSummaryAsync(int year, CancellationToken cancellationToken = default)
    {
        if (year is < 1 or > 9999) throw new InvalidPagedQueryException("year", "year must be between 1 and 9999.");
        var countsByStatus = await dbContext.Users.AsNoTracking()
            .GroupBy(user => user.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var active = countsByStatus.Where(item => item.Status == UserStatus.Active).Sum(item => item.Count);
        var deactivated = countsByStatus.Where(item => item.Status != UserStatus.Active).Sum(item => item.Count);
        return new UserStatusSummaryDto(year, active, deactivated);
    }
}
