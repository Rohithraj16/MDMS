using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class Alert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ZoneId { get; set; }
    public Guid MeterId { get; set; }
    public AlertSeverity Severity { get; set; }
    public AlertType Type { get; set; }
    public AlertStatus Status { get; set; } = AlertStatus.Open;
    public DateTimeOffset CreatedAt { get; set; }
    public string? Details { get; set; }
    /// <summary>Non-null for alerts created by the automatic rule engine; null preserves legacy rows.</summary>
    public string? ActiveRuleKey { get; set; }
    public string? Note { get; set; }
    public Guid? LastChangedByUserId { get; set; }
    public DateTimeOffset? LastChangedAt { get; set; }

    public Zone? Zone { get; set; }
    public Meter? Meter { get; set; }
}
