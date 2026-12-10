using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.API.Security;

public static class JwtTokenAccountStatusValidator
{
    public static Task<bool> IsActiveAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        dbContext.Users.AsNoTracking()
            .AnyAsync(user => user.Id == userId && user.IsActive, cancellationToken);

    public static async Task<bool> IsTokenValidAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        int? tokenVersion,
        CancellationToken cancellationToken = default)
    {
        var identityActive = await dbContext.Users.AsNoTracking()
            .AnyAsync(user => user.Id == userId && user.IsActive, cancellationToken);
        if (!identityActive)
            return false;

        if (!tokenVersion.HasValue)
            return true;

        var domainUser = await dbContext.DomainUsers.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new { user.IsActive, user.TokenVersion })
            .SingleOrDefaultAsync(cancellationToken);

        return domainUser is null || (domainUser.IsActive && domainUser.TokenVersion == tokenVersion.Value);
    }
}
