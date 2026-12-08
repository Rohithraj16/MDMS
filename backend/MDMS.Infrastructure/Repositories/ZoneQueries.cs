using MDMS.Application.Common;
using MDMS.Application.Access;
using MDMS.Application.Zones;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class ZoneQueries(ApplicationDbContext dbContext, ICurrentUser currentUser) : IZoneQueries
{
    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "name",
        "location",
        "status",
        "totalMeters"
    };

    public async Task<PagedResult<ZoneDto>> GetPagedAsync(
        PagedQuery query,
        ZoneStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "name" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
        {
            throw new InvalidPagedQueryException(
                "sortBy",
                $"sortBy must be one of: {string.Join(", ", AllowedSortFields.OrderBy(x => x))}.");
        }

        if (status.HasValue && !Enum.IsDefined(status.Value))
        {
            throw new InvalidPagedQueryException("status", "status is not a supported zone status.");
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

        IQueryable<Zone> zones = dbContext.Zones.AsNoTracking()
            .ApplyAccessScope(currentUser, zone => (Guid?)zone.Id, zone => (Guid?)zone.Id);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            zones = zones.Where(zone =>
                zone.Name.ToLower().Contains(search)
                || zone.Location.ToLower().Contains(search)
                || dbContext.Users.Where(user => user.Id == zone.AdminUserId)
                    .Select(user => user.FullName.ToLower()).FirstOrDefault()!.Contains(search));
        }

        if (status.HasValue)
        {
            zones = zones.Where(zone => zone.Status == status.Value);
        }

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var normalizedSortBy = sortBy.ToLowerInvariant();
        var orderedZones = normalizedSortBy switch
        {
            "name" => descending ? zones.OrderByDescending(zone => zone.Name).ThenBy(zone => zone.Id) : zones.OrderBy(zone => zone.Name).ThenBy(zone => zone.Id),
            "location" => descending ? zones.OrderByDescending(zone => zone.Location).ThenBy(zone => zone.Id) : zones.OrderBy(zone => zone.Location).ThenBy(zone => zone.Id),
            "status" => descending ? zones.OrderByDescending(zone => zone.Status).ThenBy(zone => zone.Id) : zones.OrderBy(zone => zone.Status).ThenBy(zone => zone.Id),
            "totalmeters" => descending
                ? zones.OrderByDescending(zone => zone.Meters.Count()).ThenBy(zone => zone.Id)
                : zones.OrderBy(zone => zone.Meters.Count()).ThenBy(zone => zone.Id),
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
                zone.Latitude,
                zone.Longitude,
                zone.Description,
                dbContext.Users.Where(user => user.Id == zone.AdminUserId)
                    .Select(user => user.FullName).FirstOrDefault(),
                zone.Meters.Count(),
                zone.Status,
                zone.Version,
                zone.AdminUserId))
            .ToListAsync(cancellationToken);

        return new PagedResult<ZoneDto>(items, totalCount, page, pageSize);
    }

    public async Task<ZoneSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var summaryRows = await dbContext.Zones.AsNoTracking()
            .ApplyAccessScope(currentUser, zone => (Guid?)zone.Id, zone => (Guid?)zone.Id)
            .Select(zone => new { zone.Status, MeterCount = zone.Meters.Count() })
            .ToListAsync(cancellationToken);

        return new ZoneSummaryDto(
            summaryRows.Count,
            summaryRows.Count(row => row.Status == ZoneStatus.Active),
            summaryRows.Count(row => row.Status == ZoneStatus.Inactive),
            summaryRows.Sum(row => row.MeterCount));
    }

    public async Task<ZoneDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        await dbContext.Zones
            .AsNoTracking()
            .ApplyAccessScope(currentUser, zone => (Guid?)zone.Id, zone => (Guid?)zone.Id)
            .Where(zone => zone.Id == id)
            .Select(zone => new ZoneDto(
                zone.Id,
                zone.Name,
                zone.Location,
                zone.Pincode,
                zone.Latitude,
                zone.Longitude,
                zone.Description,
                dbContext.Users.Where(user => user.Id == zone.AdminUserId)
                    .Select(user => user.FullName).FirstOrDefault(),
                zone.Meters.Count(),
                zone.Status,
                zone.Version,
                zone.AdminUserId))
            .SingleOrDefaultAsync(cancellationToken);
}
