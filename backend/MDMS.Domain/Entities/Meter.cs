using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class Meter
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string MeterNumber { get; set; } = string.Empty;
    public Guid OwnerUserId { get; set; }
    public Guid ZoneId { get; set; }
    public MeterStatus Status { get; set; } = MeterStatus.Active;
    public decimal LastReading { get; set; }
    public DateTimeOffset InstalledDate { get; set; }
    public TariffCategory TariffCategory { get; set; }
    public string? DeactivatedReason { get; set; }
    public DateTimeOffset? DeactivatedAt { get; set; }

    public User? OwnerUser { get; set; }
    public Zone? Zone { get; set; }
    public ICollection<MeterReading> Readings { get; set; } = new List<MeterReading>();
    public ICollection<Alert> Alerts { get; set; } = new List<Alert>();

    // Seeder invariant: derive ZoneId from the owning customer's ZoneId, then validate equality before saving.
    // This cross-entity equality cannot be guaranteed by the two independent foreign keys alone.
}
