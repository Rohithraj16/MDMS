using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class MeterReading
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MeterId { get; set; }
    public decimal Value { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public MeterReadingSource Source { get; set; }

    public Meter? Meter { get; set; }
}
