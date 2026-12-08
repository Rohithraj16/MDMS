using MDMS.Application.Access;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Authorization;

public sealed class ResourceAccessService(
    ApplicationDbContext dbContext,
    ICurrentUserService currentUser) : IResourceAccessService
{
    public async Task<ResourceAccessResult> CheckZoneAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default)
    {
        var exists = await dbContext.Zones.AsNoTracking()
            .AnyAsync(zone => zone.Id == zoneId, cancellationToken);
        if (!exists) return ResourceAccessResult.NotFound;

        return currentUser.Role switch
        {
            Role.Enterprise => ResourceAccessResult.Allowed,
            Role.ZoneAdmin when currentUser.ZoneId == zoneId => ResourceAccessResult.Allowed,
            _ => ResourceAccessResult.Forbidden
        };
    }

    public async Task<ResourceAccessResult> CheckCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var customer = await dbContext.Users.AsNoTracking()
            .Where(user => dbContext.UserRoles.Any(userRole => userRole.UserId == user.Id &&
                dbContext.Roles.Any(role => role.Id == userRole.RoleId && role.Name == "EndUser")))
            .Select(user => new { user.Id, user.ZoneId })
            .SingleOrDefaultAsync(user => user.Id == customerId, cancellationToken);
        if (customer is null) return ResourceAccessResult.NotFound;

        return currentUser.Role switch
        {
            Role.Enterprise => ResourceAccessResult.Allowed,
            Role.ZoneAdmin when currentUser.ZoneId.HasValue && currentUser.ZoneId == customer.ZoneId =>
                ResourceAccessResult.Allowed,
            Role.EndUser when currentUser.UserId == customer.Id => ResourceAccessResult.Allowed,
            _ => ResourceAccessResult.Forbidden
        };
    }

    public async Task<ResourceAccessResult> CheckUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new { item.Id, item.ZoneId })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null) return ResourceAccessResult.NotFound;

        return currentUser.Role switch
        {
            Role.Enterprise => ResourceAccessResult.Allowed,
            Role.ZoneAdmin when user.Id == currentUser.UserId ||
                                (currentUser.ZoneId.HasValue && currentUser.ZoneId == user.ZoneId) =>
                ResourceAccessResult.Allowed,
            Role.EndUser when currentUser.UserId == user.Id => ResourceAccessResult.Allowed,
            _ => ResourceAccessResult.Forbidden
        };
    }

    public async Task<ResourceAccessResult> CheckMeterAsync(
        Guid meterId,
        CancellationToken cancellationToken = default)
    {
        var meter = await dbContext.Meters.AsNoTracking()
            .Where(item => item.Id == meterId)
            .Select(item => new { item.Id, item.ZoneId, item.OwnerUserId })
            .SingleOrDefaultAsync(cancellationToken);
        if (meter is null) return ResourceAccessResult.NotFound;

        return currentUser.Role switch
        {
            Role.Enterprise => ResourceAccessResult.Allowed,
            Role.ZoneAdmin when currentUser.ZoneId.HasValue && currentUser.ZoneId == meter.ZoneId =>
                ResourceAccessResult.Allowed,
            Role.EndUser when currentUser.UserId == meter.OwnerUserId => ResourceAccessResult.Allowed,
            _ => ResourceAccessResult.Forbidden
        };
    }
}
