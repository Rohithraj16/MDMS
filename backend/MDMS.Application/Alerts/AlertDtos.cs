using MDMS.Domain.Enums;

namespace MDMS.Application.Alerts;

public sealed record AlertDto(
    Guid Id,
    string Title,
    AlertSeverity Severity,
    AlertStatus Status,
    DateTimeOffset CreatedAt,
    string MeterNumber,
    Guid ZoneId,
    string ZoneName,
    string? Details = null,
    string? Note = null,
    DateTimeOffset? LastChangedAt = null);

public sealed record AlertSummaryDto(int PendingCount, int CriticalCount);

public sealed record UpdateAlertStatusRequest(AlertStatus Status, string? Note = null);
