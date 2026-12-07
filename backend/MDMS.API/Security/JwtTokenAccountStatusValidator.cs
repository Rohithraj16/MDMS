using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.API.Security;

public static class JwtTokenAccountStatusValidator
{
    public static Task<bool> IsActiveAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        IsActiveAsync(dbContext, userId, null, cancellationToken);

    public static async Task<bool> IsActiveAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        string? securityStamp,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId && candidate.IsActive)
            .Select(candidate => new { candidate.SecurityStamp })
            .SingleOrDefaultAsync(cancellationToken);
        return user is not null && (securityStamp is null ||
            string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal));
    }
}
