using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Resource { get; set; } = string.Empty;
    public AuditLogStatus Status { get; set; }
    public DateTimeOffset Timestamp { get; set; }

    public User? User { get; set; }
}
