using System.Linq.Expressions;
using MDMS.Domain.Enums;

namespace MDMS.Application.Access;

public static class AccessScopeExtensions
{
    /// <summary>
    /// Scopes EndUser records by owner, ZoneAdmin records by zone, and leaves Enterprise records unfiltered.
    /// Use the entity's zone and owner IDs in each repository query to enforce the scope in SQL.
    /// </summary>
    public static IQueryable<T> ApplyAccessScope<T>(
        this IQueryable<T> query,
        ICurrentUser currentUser,
        Expression<Func<T, Guid?>> zoneIdSelector,
        Expression<Func<T, Guid?>> ownerUserIdSelector)
    {
        return currentUser.Role switch
        {
            Role.EndUser when currentUser.UserId.HasValue =>
                query.Where(EqualsId(ownerUserIdSelector, currentUser.UserId.Value)),
            Role.ZoneAdmin when currentUser.ZoneId.HasValue =>
                query.Where(EqualsId(zoneIdSelector, currentUser.ZoneId.Value)),
            Role.Enterprise => query,
            _ => query.Where(_ => false)
        };
    }

    private static Expression<Func<T, bool>> EqualsId<T>(
        Expression<Func<T, Guid?>> selector,
        Guid id)
    {
        var equals = Expression.Equal(
            selector.Body,
            Expression.Constant((Guid?)id, typeof(Guid?)));
        return Expression.Lambda<Func<T, bool>>(equals, selector.Parameters);
    }
}
