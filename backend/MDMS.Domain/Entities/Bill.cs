using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class Bill
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public DateOnly BillingMonth { get; set; }
    public decimal Amount { get; set; }
    public DateOnly DueDate { get; set; }
    public BillStatus Status { get; set; } = BillStatus.Pending;
    public DateTimeOffset? PaidOn { get; set; }

    public User? Customer { get; set; }
    public ICollection<BillDay> Days { get; set; } = new List<BillDay>();
}
