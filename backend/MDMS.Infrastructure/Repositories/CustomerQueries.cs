using MDMS.Application.Common;
using MDMS.Application.Access;
using MDMS.Application.Customers;
using MDMS.Application.Meters;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class CustomerQueries(ApplicationDbContext dbContext, ICurrentUser currentUser) : ICustomerQueries
{
    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    { "name", "email", "status", "meterCount", "zoneName" };

    public async Task<PagedResult<CustomerListItemDto>> GetPagedAsync(
        PagedQuery query, Guid? zoneId = null, UserStatus? status = null, CancellationToken cancellationToken = default)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "name" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
            throw new InvalidPagedQueryException("sortBy", "sortBy must be one of: email, meterCount, name, status, zoneName.");
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw new InvalidPagedQueryException("status", "status is not a supported user status.");
        var sortDir = string.IsNullOrWhiteSpace(query.SortDir) ? "asc" : query.SortDir.Trim();
        if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase) && !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidPagedQueryException("sortDir", "sortDir must be either 'asc' or 'desc'.");
        if (query.Search is { Length: > 200 })
            throw new InvalidPagedQueryException("search", "search cannot exceed 200 characters.");

        IQueryable<User> customers = dbContext.DomainUsers.AsNoTracking()
            .ApplyAccessScope(currentUser, user => user.ZoneId, user => (Guid?)user.Id)
            .Where(user => user.Role == Role.EndUser);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var emailSearch = User.NormalizeEmail(search);
            customers = customers.Where(user => user.Name.Contains(search) || user.Email.Contains(emailSearch) || user.Phone.Contains(search));
        }
        if (zoneId.HasValue) customers = customers.Where(user => user.ZoneId == zoneId.Value);
        if (status.HasValue) customers = customers.Where(user => user.IsActive == (status.Value == UserStatus.Active));

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var ordered = sortBy.ToLowerInvariant() switch
        {
            "name" => descending ? customers.OrderByDescending(user => user.Name).ThenBy(user => user.Id) : customers.OrderBy(user => user.Name).ThenBy(user => user.Id),
            "email" => descending ? customers.OrderByDescending(user => user.Email).ThenBy(user => user.Id) : customers.OrderBy(user => user.Email).ThenBy(user => user.Id),
            "status" => descending ? customers.OrderBy(user => user.IsActive).ThenBy(user => user.Id) : customers.OrderByDescending(user => user.IsActive).ThenBy(user => user.Id),
            "metercount" => descending
                ? customers.OrderByDescending(user => dbContext.Meters.Count(meter => meter.OwnerUserId == user.Id)).ThenBy(user => user.Id)
                : customers.OrderBy(user => dbContext.Meters.Count(meter => meter.OwnerUserId == user.Id)).ThenBy(user => user.Id),
            "zonename" => descending ? customers.OrderByDescending(user => user.Zone!.Name).ThenBy(user => user.Id) : customers.OrderBy(user => user.Zone!.Name).ThenBy(user => user.Id),
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };
        var totalCount = await customers.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await ordered.Skip(skip).Take(pageSize)
            .Select(user => new CustomerListItemDto(user.Id, user.Name, user.Email, user.Phone, user.ZoneId,
                user.Zone == null ? null : user.Zone.Name, dbContext.Meters.Count(meter => meter.OwnerUserId == user.Id),
                user.IsActive ? UserStatus.Active : UserStatus.Inactive,
                user.IsActive && dbContext.Users.Any(identityUser => identityUser.Id == user.Id && identityUser.PasswordHash == null)))
            .ToListAsync(cancellationToken);
        return new PagedResult<CustomerListItemDto>(items, totalCount, page, pageSize);
    }

    public async Task<CustomerDetailsDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var customer = await dbContext.DomainUsers.AsNoTracking()
            .ApplyAccessScope(currentUser, user => user.ZoneId, user => (Guid?)user.Id)
            .Where(user => user.Id == id && user.Role == Role.EndUser)
            .Select(user => new
            {
                user.Id, user.Name, user.Email, user.Phone, user.ZoneId,
                ZoneName = user.Zone == null ? null : user.Zone.Name,
                MeterCount = dbContext.Meters.Count(meter => meter.OwnerUserId == user.Id), user.IsActive,
                InvitePending = user.IsActive && dbContext.Users.Any(identityUser => identityUser.Id == user.Id && identityUser.PasswordHash == null)
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (customer is null) return null;

        var pageItems = await dbContext.Meters.AsNoTracking()
            .ApplyAccessScope(currentUser, meter => (Guid?)meter.ZoneId, meter => (Guid?)meter.OwnerUserId)
            .Where(meter => meter.OwnerUserId == customer.Id)
            .OrderBy(meter => meter.MeterNumber)
            .Select(meter => new
            {
                meter.Id, meter.MeterNumber,
                OwnerName = dbContext.Users.Where(identityUser => identityUser.Id == meter.OwnerUserId)
                    .Select(identityUser => identityUser.FullName).FirstOrDefault()!,
                meter.ZoneId,
                ZoneName = meter.Zone!.Name, meter.Status, meter.LastReading
            })
            .ToListAsync(cancellationToken);
        var meterIds = pageItems.Select(meter => meter.Id).ToArray();
        var latestByMeter = meterIds.Length == 0
            ? new Dictionary<Guid, DateTimeOffset>()
            : await dbContext.MeterReadings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId))
                .GroupBy(reading => reading.MeterId)
                .Select(group => new { MeterId = group.Key, Latest = group.Max(reading => reading.Timestamp) })
                .ToDictionaryAsync(item => item.MeterId, item => item.Latest, cancellationToken);
        var meters = pageItems.Select(meter => new MeterListItemDto(meter.Id, meter.MeterNumber, meter.OwnerName,
            meter.ZoneId, meter.ZoneName, meter.Status, meter.LastReading, latestByMeter.GetValueOrDefault(meter.Id))).ToList();

        return new CustomerDetailsDto(customer.Id, customer.Name, customer.Email, customer.Phone, customer.ZoneId,
            customer.ZoneName, customer.MeterCount,
            customer.IsActive ? UserStatus.Active : UserStatus.Inactive, meters, customer.InvitePending);
    }
}
