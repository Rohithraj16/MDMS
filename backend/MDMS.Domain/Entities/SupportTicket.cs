using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class SupportTicket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TicketNumber { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public Guid? ZoneId { get; set; }
    public Guid? BillId { get; set; }
    public Guid? PaymentId { get; set; }
    public SupportTicketCategory Category { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public SupportTicketStatus Status { get; set; } = SupportTicketStatus.Open;
    public string? ResolutionNote { get; set; }
    public Guid? AssignedToUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAt { get; set; }

    public User? User { get; set; }
    public Zone? Zone { get; set; }
    public Bill? Bill { get; set; }
    public Payment? Payment { get; set; }
    public User? AssignedToUser { get; set; }
}
