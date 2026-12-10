using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class ProfileChangeRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Role RequesterRole { get; set; }
    public Guid? ZoneId { get; set; }
    public string CurrentName { get; set; } = string.Empty;
    public string CurrentEmail { get; set; } = string.Empty;
    public string CurrentPhone { get; set; } = string.Empty;
    public string RequestedName { get; set; } = string.Empty;
    public string RequestedEmail { get; set; } = string.Empty;
    public string RequestedPhone { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public ProfileChangeStatus Status { get; set; } = ProfileChangeStatus.Pending;
    public Guid? ReviewedByUserId { get; set; }
    public string? ReviewerNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }

    public User? User { get; set; }
    public Zone? Zone { get; set; }
    public User? ReviewedByUser { get; set; }
}
