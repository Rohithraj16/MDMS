using System.Globalization;
using MDMS.Application.Alerts;
using MDMS.Application.Common;
using MDMS.Application.Meters;
using MDMS.Application.Notifications;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Readings;

public sealed class ReadingIngestionService(
    ApplicationDbContext db,
    TimeProvider clock,
    INotificationEventPublisher notificationPublisher) : IReadingIngestionService
{
    public ReadingIngestionService(ApplicationDbContext db, TimeProvider clock)
        : this(db, clock, new Notifications.NotificationEventPublisher(db, clock))
    {
    }
    public async Task<ReadingIngestionResult> AddAsync(
        Guid meterId,
        decimal value,
        DateTimeOffset timestamp,
        Guid? actorUserId,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        if (value < 0 || timestamp > now.AddMinutes(5))
            throw new InvalidPagedQueryException("reading", "Reading must be non-negative and cannot be more than five minutes in the future.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockMeterAsync(meterId, cancellationToken);
        var meter = await db.Meters.Include(item => item.Zone).Include(item => item.OwnerUser)
            .SingleOrDefaultAsync(item => item.Id == meterId, cancellationToken)
            ?? throw new KeyNotFoundException("The meter was not found.");
        if (meter.Status != MeterStatus.Active || meter.OwnerUser is not { IsActive: true } || meter.Zone is not { Status: ZoneStatus.Active })
            throw new InvalidPagedQueryException("meterId", "Readings can only be added for an active meter, customer, and zone.");
        var previous = await db.MeterReadings.Where(reading => reading.MeterId == meterId)
            .OrderByDescending(reading => reading.Timestamp).ThenByDescending(reading => reading.Id)
            .Select(reading => new { reading.Value, reading.Timestamp })
            .FirstOrDefaultAsync(cancellationToken);
        if (previous is not null && timestamp <= previous.Timestamp)
            throw new InvalidPagedQueryException("timestamp", "Reading timestamp must be later than the latest saved reading.");
        if (previous is not null && value < previous.Value)
            throw new InvalidPagedQueryException("value", "Cumulative meter readings cannot decrease.");

        var reading = new MeterReading
        {
            MeterId = meterId,
            Value = value,
            Timestamp = timestamp.ToUniversalTime(),
            Source = MeterReadingSource.Automatic
        };
        meter.LastReading = value;
        db.MeterReadings.Add(reading);
        var alerts = previous is null
            ? new List<Alert>()
            : await EvaluateReadingAsync(meter, previous.Value, previous.Timestamp, reading, cancellationToken);
        await AddNotificationsAsync(meter, alerts, cancellationToken);
        AddActorAudit(actorUserId, "MeterReadingAdded", $"Meter:{meterId};Value:{value.ToString(CultureInfo.InvariantCulture)};Alerts:{alerts.Count}", now);
        foreach (var alert in alerts)
            AddActorAudit(actorUserId, "AlertCreated", $"Alert:{alert.Id};Meter:{meterId};Rule:{alert.Type};Details:{alert.Details}", now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var dtoAlerts = alerts.Select(alert => new AlertDto(
            alert.Id, alert.Type.ToString(), alert.Severity, alert.Status, alert.CreatedAt,
            meter.MeterNumber, meter.ZoneId, meter.Zone!.Name, alert.Details, alert.Note, alert.LastChangedAt)).ToList();
        return new ReadingIngestionResult(new MeterReadingDto(reading.Timestamp, reading.Value,
            previous is null ? null : reading.Value - previous.Value, null), dtoAlerts);
    }

    public async Task<int> CheckInactiveMetersAsync(CancellationToken cancellationToken = default)
    {
        var meters = await db.Meters.AsNoTracking()
            .Where(meter => meter.Status == MeterStatus.Active && meter.OwnerUser!.IsActive)
            .Select(meter => new
            {
                meter.Id, meter.MeterNumber, meter.ZoneId, meter.OwnerUserId,
                ZoneName = meter.Zone!.Name,
                ZoneAdminUserId = meter.Zone!.AdminUserId,
                LastReadingAt = db.MeterReadings.Where(reading => reading.MeterId == meter.Id)
                    .Max(reading => (DateTimeOffset?)reading.Timestamp),
                meter.InstalledDate
            }).ToListAsync(cancellationToken);
        var createdCount = 0;
        var now = clock.GetUtcNow();
        foreach (var meter in meters)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await LockMeterAsync(meter.Id, cancellationToken);
            var settings = await GetThresholdsAsync(meter.ZoneId, cancellationToken);
            var lastAt = meter.LastReadingAt ?? meter.InstalledDate;
            if (lastAt > now.AddDays(-settings.InactiveMeterDays))
            {
                await transaction.CommitAsync(cancellationToken);
                continue;
            }
            var activeAlert = await db.Alerts.AnyAsync(alert => alert.MeterId == meter.Id &&
                alert.Type == AlertType.InactiveMeter && alert.Status != AlertStatus.Resolved, cancellationToken);
            if (activeAlert)
            {
                await transaction.CommitAsync(cancellationToken);
                continue;
            }
            var alert = new Alert
            {
                MeterId = meter.Id,
                ZoneId = meter.ZoneId,
                Type = AlertType.InactiveMeter,
                ActiveRuleKey = ActiveKey(meter.Id, AlertType.InactiveMeter),
                Severity = AlertSeverity.Critical,
                Status = AlertStatus.Open,
                CreatedAt = now,
                Details = $"No meter reading has arrived for more than {settings.InactiveMeterDays} days."
            };
            db.Alerts.Add(alert);
            await AddNotificationsAsync(meter.OwnerUserId, meter.ZoneAdminUserId, meter.ZoneId,
                meter.MeterNumber, alert, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            createdCount++;
        }
        return createdCount;
    }

    private async Task<List<Alert>> EvaluateReadingAsync(
        Meter meter,
        decimal previousValue,
        DateTimeOffset previousAt,
        MeterReading reading,
        CancellationToken cancellationToken)
    {
        var alerts = new List<Alert>();
        var elapsed = reading.Timestamp - previousAt;
        var thresholds = await GetThresholdsAsync(meter.ZoneId, cancellationToken);
        var elapsedDays = Math.Max((decimal)elapsed.TotalDays, 1m / 1440m);
        var dailyUnits = (reading.Value - previousValue) / elapsedDays;
        if (dailyUnits > thresholds.HighConsumption)
            alerts.Add(CreateAlert(meter, AlertType.HighConsumption,
                dailyUnits > thresholds.HighConsumption * 2 ? AlertSeverity.Critical : AlertSeverity.Warning,
                $"Daily rate {dailyUnits:0.###} kWh exceeded the {thresholds.HighConsumption:0.###} kWh threshold.", reading.Timestamp));
        else if (dailyUnits < thresholds.LowConsumption)
            alerts.Add(CreateAlert(meter, AlertType.LowConsumption, AlertSeverity.Warning,
                $"Daily rate {dailyUnits:0.###} kWh fell below the {thresholds.LowConsumption:0.###} kWh threshold.", reading.Timestamp));

        if (elapsed.TotalMinutes > thresholds.AbnormalFrequencyMinutes)
            alerts.Add(CreateAlert(meter, AlertType.AbnormalFrequency,
                elapsed.TotalMinutes > thresholds.AbnormalFrequencyMinutes * 3 ? AlertSeverity.Critical : AlertSeverity.Warning,
                $"Gap between readings was {elapsed.TotalMinutes:0} minutes; configured maximum is {thresholds.AbnormalFrequencyMinutes} minutes.", reading.Timestamp));
        if (elapsed.TotalDays > thresholds.InactiveMeterDays)
            alerts.Add(CreateAlert(meter, AlertType.InactiveMeter, AlertSeverity.Critical,
                $"No reading arrived for {elapsed.TotalDays:0.#} days.", reading.Timestamp));

        var result = new List<Alert>();
        foreach (var alert in alerts)
        {
            if (await db.Alerts.AnyAsync(existing => existing.MeterId == meter.Id && existing.Type == alert.Type &&
                    existing.Status != AlertStatus.Resolved, cancellationToken))
                continue;
            result.Add(alert);
            db.Alerts.Add(alert);
        }
        return result;
    }

    private static Alert CreateAlert(Meter meter, AlertType type, AlertSeverity severity, string details, DateTimeOffset createdAt) => new()
    {
        MeterId = meter.Id,
        ZoneId = meter.ZoneId,
        Type = type,
        ActiveRuleKey = ActiveKey(meter.Id, type),
        Severity = severity,
        Status = AlertStatus.Open,
        Details = details,
        CreatedAt = createdAt
    };

    private async Task AddNotificationsAsync(Meter meter, IReadOnlyCollection<Alert> alerts, CancellationToken cancellationToken)
    {
        foreach (var alert in alerts)
            await AddNotificationsAsync(meter.OwnerUserId, alert.Severity == AlertSeverity.Critical ? meter.Zone?.AdminUserId : null,
                meter.ZoneId, meter.MeterNumber, alert, cancellationToken);
    }

    private async Task AddNotificationsAsync(
        Guid ownerId, Guid? zoneAdminId, Guid zoneId, string meterNumber, Alert alert,
        CancellationToken cancellationToken)
    {
        var zoneAlertPref = await db.ZoneSettings.AsNoTracking()
            .Where(s => s.ZoneId == zoneId && s.Key == "AlertNotificationsEnabled")
            .Select(s => s.Value)
            .SingleOrDefaultAsync(cancellationToken);
        if (string.Equals(zoneAlertPref, "false", StringComparison.OrdinalIgnoreCase))
            return;

        var recipients = new List<Guid> { ownerId };
        if (alert.Severity == AlertSeverity.Critical && zoneAdminId.HasValue)
            recipients.Add(zoneAdminId.Value);
        foreach (var userId in recipients)
            await notificationPublisher.PublishAsync(userId, NotificationType.MeterAlert,
                $"{alert.Severity} meter alert",
                $"{alert.Severity} alert for meter {meterNumber} in zone {zoneId}: {alert.Details}",
                cancellationToken);
    }

    private async Task<AlertThresholds> GetThresholdsAsync(Guid zoneId, CancellationToken cancellationToken)
    {
        var values = await db.ZoneSettings.AsNoTracking().Where(setting => setting.ZoneId == zoneId)
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);
        return new AlertThresholds(
            ReadDecimal(values, "HighConsumptionThreshold", 100m),
            ReadDecimal(values, "LowConsumptionThresholdKwh", 1m),
            ReadInt(values, "AbnormalReadingFrequencyMinutes", 180),
            ReadInt(values, "InactiveMeterDays", 3));
    }

    private static decimal ReadDecimal(IReadOnlyDictionary<string, string> values, string key, decimal fallback) =>
        values.TryGetValue(key, out var value) && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed : fallback;

    private static int ReadInt(IReadOnlyDictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed : fallback;

    private static string ActiveKey(Guid meterId, AlertType type) => $"{meterId:N}:{(int)type}";

    private void AddActorAudit(Guid? actorUserId, string action, string resource, DateTimeOffset timestamp)
    {
        if (actorUserId is Guid userId)
            db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = action,
                Resource = resource,
                Status = AuditLogStatus.Success,
                Timestamp = timestamp
            });
    }

    private async Task LockMeterAsync(Guid meterId, CancellationToken cancellationToken)
    {
        if (!db.Database.IsNpgsql()) return;
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0}, {1})",
            new object[] { 1296323405, BitConverter.ToInt32(meterId.ToByteArray(), 0) }, cancellationToken);
    }

    private sealed record AlertThresholds(decimal HighConsumption, decimal LowConsumption, int AbnormalFrequencyMinutes, int InactiveMeterDays);
}
