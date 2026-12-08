using MDMS.Application.Access;
using MDMS.Application.AuditLogs;
using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class AuditLogQueries(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser) : IAuditLogQueries
{
    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    { "timestamp", "userName", "action", "status" };

    public async Task<PagedResult<AuditLogDto>> GetPagedAsync(
        PagedQuery query,
        Guid? userId = null,
        AuditLogStatus? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var ordered = BuildOrderedQuery(query, userId, status, from, to, out var auditLogs);
        var totalCount = await auditLogs.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await ordered.Skip(skip).Take(pageSize)
            .Select(log => new AuditLogDto(
                log.Id,
                log.Timestamp,
                dbContext.Users.Where(user => user.Id == log.UserId).Select(user => user.FullName).FirstOrDefault()!,
                log.Action,
                log.Resource,
                log.Status))
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditLogDto>(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetFilteredAsync(
        PagedQuery query,
        Guid? userId = null,
        AuditLogStatus? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        int maxRows = 10000,
        CancellationToken cancellationToken = default)
    {
        var ordered = BuildOrderedQuery(query, userId, status, from, to, out _);
        return await ordered
            .Take(Math.Clamp(maxRows, 1, 10000))
            .Select(log => new AuditLogDto(
                log.Id,
                log.Timestamp,
                dbContext.Users.Where(user => user.Id == log.UserId).Select(user => user.FullName).FirstOrDefault()!,
                log.Action,
                log.Resource,
                log.Status))
            .ToListAsync(cancellationToken);
    }

    public async Task<byte[]> ExportCsvAsync(
        PagedQuery query,
        Guid? userId = null,
        AuditLogStatus? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var items = await GetFilteredAsync(query, userId, status, from, to, 10000, cancellationToken);
        return CsvFormatting.BuildCsvBytes(
            ["TimestampUtc", "UserName", "Action", "Resource", "Status"],
            items.Select(log => new[]
            {
                CsvFormatting.FormatTimestamp(log.Timestamp),
                CsvFormatting.EscapeText(log.UserName),
                CsvFormatting.EscapeText(log.Action),
                CsvFormatting.EscapeText(log.Resource),
                CsvFormatting.EscapeText(log.Status.ToString())
            }));
    }

    private IOrderedQueryable<AuditLog> BuildOrderedQuery(
        PagedQuery query,
        Guid? userId,
        AuditLogStatus? status,
        DateOnly? from,
        DateOnly? to,
        out IQueryable<AuditLog> filtered)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "timestamp" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
            throw new InvalidPagedQueryException("sortBy", "sortBy must be one of: action, status, timestamp, userName.");
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw new InvalidPagedQueryException("status", "status is not a supported audit log status.");

        var sortDir = string.IsNullOrWhiteSpace(query.SortDir) ? "desc" : query.SortDir.Trim();
        if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase) &&
            !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidPagedQueryException("sortDir", "sortDir must be either 'asc' or 'desc'.");
        if (from.HasValue && to.HasValue && from.Value > to.Value)
            throw new InvalidPagedQueryException("from", "from must be on or before to.");
        if (query.Search is { Length: > 200 })
            throw new InvalidPagedQueryException("search", "search cannot exceed 200 characters.");

        IQueryable<AuditLog> auditLogs = dbContext.AuditLogs.AsNoTracking()
            .ApplyAccessScope(currentUser,
                log => dbContext.Users.Where(user => user.Id == log.UserId).Select(user => user.ZoneId).FirstOrDefault(),
                log => (Guid?)null);
        if (userId.HasValue)
            auditLogs = auditLogs.Where(log => log.UserId == userId.Value);
        if (status.HasValue)
            auditLogs = auditLogs.Where(log => log.Status == status.Value);
        if (from.HasValue)
        {
            var fromTimestamp = new DateTimeOffset(from.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            auditLogs = auditLogs.Where(log => log.Timestamp >= fromTimestamp);
        }
        if (to.HasValue && to.Value < DateOnly.MaxValue)
        {
            var toExclusive = new DateTimeOffset(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            auditLogs = auditLogs.Where(log => log.Timestamp < toExclusive);
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            auditLogs = auditLogs.Where(log =>
                log.Action.Contains(search) ||
                log.Resource.Contains(search) ||
                dbContext.Users.Where(user => user.Id == log.UserId)
                    .Select(user => user.FullName).FirstOrDefault()!.Contains(search));
        }

        filtered = auditLogs;
        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        return sortBy.ToLowerInvariant() switch
        {
            "timestamp" => descending
                ? auditLogs.OrderByDescending(log => log.Timestamp).ThenBy(log => log.Id)
                : auditLogs.OrderBy(log => log.Timestamp).ThenBy(log => log.Id),
            "username" => descending
                ? auditLogs.OrderByDescending(log => dbContext.Users.Where(user => user.Id == log.UserId).Select(user => user.FullName).FirstOrDefault()).ThenBy(log => log.Id)
                : auditLogs.OrderBy(log => dbContext.Users.Where(user => user.Id == log.UserId).Select(user => user.FullName).FirstOrDefault()).ThenBy(log => log.Id),
            "action" => descending
                ? auditLogs.OrderByDescending(log => log.Action).ThenBy(log => log.Id)
                : auditLogs.OrderBy(log => log.Action).ThenBy(log => log.Id),
            "status" => descending
                ? auditLogs.OrderByDescending(log => log.Status).ThenBy(log => log.Id)
                : auditLogs.OrderBy(log => log.Status).ThenBy(log => log.Id),
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };
    }
}
