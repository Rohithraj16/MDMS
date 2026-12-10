using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.Alerts;

public interface IAlertQueries
{
    Task<PagedResult<AlertDto>> GetPagedAsync(
        PagedQuery query,
        Guid? zoneId = null,
        AlertSeverity? severity = null,
        AlertStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<AlertSummaryDto> GetSummaryAsync(Guid? zoneId = null, CancellationToken cancellationToken = default);

    Task<AlertStatusUpdateResult> UpdateStatusAsync(
        Guid alertId,
        AlertStatus status,
        string? note = null,
        CancellationToken cancellationToken = default);
}

public enum AlertUpdateOutcome
{
    Success,
    NotFound,
    Forbidden
}

public sealed record AlertStatusUpdateResult(
    AlertUpdateOutcome Outcome,
    AlertDto? Alert = null);
