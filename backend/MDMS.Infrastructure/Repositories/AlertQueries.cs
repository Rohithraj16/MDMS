using MDMS.Application.Access;
using MDMS.Application.Alerts;
using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class AlertQueries(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IAlertQueries
{
    public AlertQueries(ApplicationDbContext dbContext, ICurrentUser currentUser)
        : this(dbContext, currentUser, TimeProvider.System)
    {
    }
    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    { "createdAt", "severity", "status", "zoneName" };

    public async Task<PagedResult<AlertDto>> GetPagedAsync(
        PagedQuery query,
        Guid? zoneId = null,
        AlertSeverity? severity = null,
        AlertStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "createdAt" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
            throw new InvalidPagedQueryException("sortBy", "sortBy must be one of: createdAt, severity, status, zoneName.");
        if (severity.HasValue && !Enum.IsDefined(severity.Value))
            throw new InvalidPagedQueryException("severity", "severity is not a supported alert severity.");
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw new InvalidPagedQueryException("status", "status is not a supported alert status.");

        var sortDir = string.IsNullOrWhiteSpace(query.SortDir) ? "desc" : query.SortDir.Trim();
        if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase) &&
            !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidPagedQueryException("sortDir", "sortDir must be either 'asc' or 'desc'.");
        if (query.Search is { Length: > 200 })
            throw new InvalidPagedQueryException("search", "search cannot exceed 200 characters.");

        IQueryable<Alert> alerts = dbContext.Alerts.AsNoTracking()
            .ApplyAccessScope(currentUser, alert => (Guid?)alert.ZoneId, alert => (Guid?)null);
        if (zoneId.HasValue)
            alerts = alerts.Where(alert => alert.ZoneId == zoneId.Value);
        if (severity.HasValue)
            alerts = alerts.Where(alert => alert.Severity == severity.Value);
        if (status.HasValue)
            alerts = alerts.Where(alert => alert.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var matchingTypes = Enum.GetValues<AlertType>()
                .Where(type => type.ToString().Contains(search, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            alerts = alerts.Where(alert =>
                alert.Meter!.MeterNumber.Contains(search) ||
                alert.Zone!.Name.Contains(search) ||
                matchingTypes.Contains(alert.Type));
        }

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var ordered = sortBy.ToLowerInvariant() switch
        {
            "createdat" => descending
                ? alerts.OrderByDescending(alert => alert.CreatedAt).ThenBy(alert => alert.Id)
                : alerts.OrderBy(alert => alert.CreatedAt).ThenBy(alert => alert.Id),
            "severity" => descending
                ? alerts.OrderByDescending(alert => alert.Severity).ThenBy(alert => alert.Id)
                : alerts.OrderBy(alert => alert.Severity).ThenBy(alert => alert.Id),
            "status" => descending
                ? alerts.OrderByDescending(alert => alert.Status).ThenBy(alert => alert.Id)
                : alerts.OrderBy(alert => alert.Status).ThenBy(alert => alert.Id),
            "zonename" => descending
                ? alerts.OrderByDescending(alert => alert.Zone!.Name).ThenBy(alert => alert.Id)
                : alerts.OrderBy(alert => alert.Zone!.Name).ThenBy(alert => alert.Id),
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };

        var totalCount = await alerts.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await ordered.Skip(skip).Take(pageSize)
            .Select(alert => new AlertDto(
                alert.Id,
                alert.Type.ToString(),
                alert.Severity,
                alert.Status,
                alert.CreatedAt,
                alert.Meter!.MeterNumber,
                alert.ZoneId,
                alert.Zone!.Name,
                alert.Details,
                alert.Note,
                alert.LastChangedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<AlertDto>(items, totalCount, page, pageSize);
    }

    public async Task<AlertSummaryDto> GetSummaryAsync(
        Guid? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Alert> alerts = dbContext.Alerts.AsNoTracking()
            .ApplyAccessScope(currentUser, alert => (Guid?)alert.ZoneId, alert => (Guid?)null);
        if (zoneId.HasValue)
            alerts = alerts.Where(alert => alert.ZoneId == zoneId.Value);

        var pendingCount = await alerts.CountAsync(alert => alert.Status == AlertStatus.Open, cancellationToken);
        var criticalCount = await alerts.CountAsync(
            alert => alert.Severity == AlertSeverity.Critical && alert.Status != AlertStatus.Resolved,
            cancellationToken);
        return new AlertSummaryDto(pendingCount, criticalCount);
    }

    public async Task<AlertStatusUpdateResult> UpdateStatusAsync(
        Guid alertId,
        AlertStatus status,
        string? note = null,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(status))
            throw new InvalidPagedQueryException("status", "status is not a supported alert status.");
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (status != AlertStatus.Open && note is null)
            throw new InvalidPagedQueryException("note", "Add a note when acknowledging or resolving an alert.");
        if (note?.Length > 2000)
            throw new InvalidPagedQueryException("note", "Alert notes cannot exceed 2,000 characters.");

        var alert = await dbContext.Alerts
            .Include(a => a.Meter)
            .Include(a => a.Zone)
            .SingleOrDefaultAsync(a => a.Id == alertId, cancellationToken);
        if (alert is null)
            return new AlertStatusUpdateResult(AlertUpdateOutcome.NotFound);

        if (currentUser.Role == Role.ZoneAdmin && (!currentUser.ZoneId.HasValue || alert.ZoneId != currentUser.ZoneId.Value))
            return new AlertStatusUpdateResult(AlertUpdateOutcome.Forbidden);

        if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise))
            return new AlertStatusUpdateResult(AlertUpdateOutcome.Forbidden);

        if (alert.Status == AlertStatus.Resolved && status != AlertStatus.Resolved)
            throw new InvalidPagedQueryException("status", "Resolved alerts cannot be reopened.");
        if (status == AlertStatus.Open && alert.Status != AlertStatus.Open)
            throw new InvalidPagedQueryException("status", "Alerts can only move from Open to Acknowledged or Resolved.");
        if (alert.Status == status)
            return new AlertStatusUpdateResult(AlertUpdateOutcome.Success, new AlertDto(
                alert.Id, alert.Type.ToString(), alert.Severity, alert.Status, alert.CreatedAt,
                alert.Meter!.MeterNumber, alert.ZoneId, alert.Zone!.Name, alert.Details, alert.Note, alert.LastChangedAt));

        alert.Status = status;
        alert.Note = note;
        if (status == AlertStatus.Resolved)
            alert.ActiveRuleKey = null;
        if (currentUser.UserId is Guid actorId)
        {
            alert.LastChangedByUserId = actorId;
            alert.LastChangedAt = timeProvider.GetUtcNow();
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = status == AlertStatus.Acknowledged ? "AlertAcknowledged" : "AlertResolved",
                Resource = $"Alert:{alert.Id};Status:{status};Note:{note}",
                Status = AuditLogStatus.Success,
                Timestamp = timeProvider.GetUtcNow()
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AlertStatusUpdateResult(
            AlertUpdateOutcome.Success,
            new AlertDto(
                alert.Id,
                alert.Type.ToString(),
                alert.Severity,
                alert.Status,
                alert.CreatedAt,
                alert.Meter!.MeterNumber,
                alert.ZoneId,
                alert.Zone!.Name,
                alert.Details,
                alert.Note,
                alert.LastChangedAt));
    }
}
