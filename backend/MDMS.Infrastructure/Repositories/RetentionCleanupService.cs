using System.Globalization;
using MDMS.Application.Settings;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class RetentionCleanupService(ApplicationDbContext db, TimeProvider clock) : IRetentionCleanupService
{
    public async Task<RetentionCleanupResult> RunAsync(Guid? actorUserId = null, CancellationToken cancellationToken = default)
    {
        var settings = await db.EnterpriseSettings.AsNoTracking()
            .Where(setting => setting.Key == "DataRetentionDays" || setting.Key == "AuditLogRetentionDays")
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);
        var dataDays = ReadDays(settings, "DataRetentionDays", 365);
        var auditDays = ReadDays(settings, "AuditLogRetentionDays", 365);
        var now = clock.GetUtcNow();
        var dataCutoff = now.AddDays(-dataDays);
        var auditCutoff = now.AddDays(-auditDays);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(734201, 19)", cancellationToken);

        var oldReadings = db.MeterReadings.Where(reading => reading.Timestamp < dataCutoff);
        var readingsRemoved = await oldReadings.CountAsync(cancellationToken);
        // Keep each meter's newest pre-cutoff cumulative value as a baseline for future usage.
        await db.MeterReadings.Where(reading => reading.Timestamp < dataCutoff &&
                !db.MeterReadings.Any(other => other.MeterId == reading.MeterId &&
                    other.Timestamp < dataCutoff &&
                    other.Timestamp > reading.Timestamp))
            .ExecuteDeleteAsync(cancellationToken);

        var notificationsRemoved = await db.Notifications
            .Where(notification => notification.CreatedAt < dataCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var deliveriesRemoved = await db.NotificationDeliveries
            .Where(delivery => delivery.CreatedAt < dataCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var auditRemoved = await db.AuditLogs
            .Where(log => log.Timestamp < auditCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        var auditActorId = actorUserId ?? await db.DomainUsers.AsNoTracking()
            .Where(user => user.Role == Role.Enterprise)
            .OrderBy(user => user.Id)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (auditActorId.HasValue)
        {
            db.AuditLogs.Add(new AuditLog
            {
                UserId = auditActorId.Value,
                Action = "RetentionCleanup",
                Resource = $"Readings:{readingsRemoved};Notifications:{notificationsRemoved};Deliveries:{deliveriesRemoved};Audit:{auditRemoved}",
                Status = AuditLogStatus.Success,
                Timestamp = now
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new RetentionCleanupResult(readingsRemoved, notificationsRemoved, deliveriesRemoved,
            auditRemoved, dataCutoff, auditCutoff);
    }

    private static int ReadDays(IReadOnlyDictionary<string, string> settings, string key, int fallback) =>
        settings.TryGetValue(key, out var value) && int.TryParse(value, NumberStyles.None,
            CultureInfo.InvariantCulture, out var parsed) && parsed is >= 30 and <= 3650
            ? parsed
            : fallback;
}
