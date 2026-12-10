using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class Bill
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    /// <summary>Null only for legacy Phase 2 bills; generated Phase 3 bills are meter-specific.</summary>
    public Guid? MeterId { get; set; }
    public DateOnly BillingMonth { get; set; }
    public decimal Amount { get; set; }
    public decimal EnergyCharge { get; set; }
    public decimal FixedCharge { get; set; }
    public decimal Tax { get; set; }
    public decimal LateFee { get; set; }
    public DateOnly DueDate { get; set; }
    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DueReminderSentAt { get; set; }
    public BillStatus Status { get; set; } = BillStatus.Pending;
    public DateTimeOffset? PaidOn { get; set; }

    public User? Customer { get; set; }
    public Meter? Meter { get; set; }
    public ICollection<BillDay> Days { get; set; } = new List<BillDay>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
}
