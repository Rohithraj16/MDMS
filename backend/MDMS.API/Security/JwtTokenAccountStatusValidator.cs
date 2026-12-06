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
}
