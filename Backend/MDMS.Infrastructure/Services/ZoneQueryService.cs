using System.Linq.Expressions;
using MDMS.Application.Common;
using MDMS.Application.Zones;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class ZoneQueryService(ApplicationDbContext dbContext) : IZoneQueryService
{
    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "name",
        "location",
        "pincode",
        "status"
    };

    // This endpoint permits searching only these Zone fields; clients cannot provide property names.
    private static readonly HashSet<string> SearchFields = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(Zone.Name),
        nameof(Zone.Location),
        nameof(Zone.Pincode)
    };

    public async Task<PagedResult<ZoneDto>> GetPagedAsync(PagedQuery query, CancellationToken cancellationToken = default)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "name" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
        {
            throw new InvalidPagedQueryException(
                "sortBy",
                $"sortBy must be one of: {string.Join(", ", AllowedSortFields.OrderBy(x => x))}.");
        }

        var sortDir = string.IsNullOrWhiteSpace(query.SortDir) ? "asc" : query.SortDir.Trim();
        if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase)
            && !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidPagedQueryException("sortDir", "sortDir must be either 'asc' or 'desc'.");
        }

        if (query.Search is { Length: > 200 })
        {
            throw new InvalidPagedQueryException("search", "search cannot exceed 200 characters.");
        }

        IQueryable<Zone> zones = dbContext.Zones.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            var matchingFields = new List<Expression<Func<Zone, bool>>>(3);
            if (SearchFields.Contains(nameof(Zone.Name)))
            {
                matchingFields.Add(zone => EF.Functions.ILike(zone.Name, pattern));
            }
            if (SearchFields.Contains(nameof(Zone.Location)))
            {
                matchingFields.Add(zone => EF.Functions.ILike(zone.Location, pattern));
            }
            if (SearchFields.Contains(nameof(Zone.Pincode)))
            {
                matchingFields.Add(zone => EF.Functions.ILike(zone.Pincode, pattern));
            }

            if (matchingFields.Count > 0)
            {
                var predicate = matchingFields.Aggregate((left, right) =>
                    Expression.Lambda<Func<Zone, bool>>(
                        Expression.OrElse(
                            left.Body,
                            new ParameterReplaceVisitor(right.Parameters[0], left.Parameters[0]).Visit(right.Body)!),
                        left.Parameters[0]));
                zones = zones.Where(predicate);
            }
        }

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var normalizedSortBy = sortBy.ToLowerInvariant();
        var orderedZones = normalizedSortBy switch
        {
            "name" => descending ? zones.OrderByDescending(zone => zone.Name) : zones.OrderBy(zone => zone.Name),
            "location" => descending ? zones.OrderByDescending(zone => zone.Location) : zones.OrderBy(zone => zone.Location),
            "pincode" => descending ? zones.OrderByDescending(zone => zone.Pincode) : zones.OrderBy(zone => zone.Pincode),
            "status" => descending ? zones.OrderByDescending(zone => zone.Status) : zones.OrderBy(zone => zone.Status),
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };

        var totalCount = await zones.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await orderedZones
            .Skip(skip)
            .Take(pageSize)
            .Select(zone => new ZoneDto(
                zone.Id,
                zone.Name,
                zone.Location,
                zone.Pincode,
                zone.Description,
                zone.AdminUserId,
                zone.Status))
            .ToListAsync(cancellationToken);

        return new PagedResult<ZoneDto>(items, totalCount, page, pageSize);
    }

    public async Task<ZoneDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        await dbContext.Zones
            .AsNoTracking()
            .Where(zone => zone.Id == id)
            .Select(zone => new ZoneDto(
                zone.Id,
                zone.Name,
                zone.Location,
                zone.Pincode,
                zone.Description,
                zone.AdminUserId,
                zone.Status))
            .SingleOrDefaultAsync(cancellationToken);

    private sealed class ParameterReplaceVisitor(ParameterExpression source, ParameterExpression target) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == source ? target : base.VisitParameter(node);
    }
}
