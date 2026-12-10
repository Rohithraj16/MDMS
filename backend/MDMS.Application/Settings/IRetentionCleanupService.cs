namespace MDMS.Application.Settings;

public sealed record RetentionCleanupResult(
    int MeterReadingsRemoved,
    int NotificationsRemoved,
    int NotificationDeliveriesRemoved,
    int AuditEntriesRemoved,
    DateTimeOffset DataCutoffUtc,
    DateTimeOffset AuditCutoffUtc);

public interface IRetentionCleanupService
{
    Task<RetentionCleanupResult> RunAsync(Guid? actorUserId = null, CancellationToken cancellationToken = default);
}
