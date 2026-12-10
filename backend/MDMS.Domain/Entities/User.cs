using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Role Role { get; set; }
    public Guid? ZoneId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public int TokenVersion { get; set; } = 1;
    public bool EmailNotificationsEnabled { get; set; } = true;
    public bool SmsNotificationsEnabled { get; set; } = false;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeactivatedAt { get; set; }

    public Zone? Zone { get; set; }
    public ICollection<Zone> AdministeredZones { get; set; } = new List<Zone>();
    public ICollection<Meter> OwnedMeters { get; set; } = new List<Meter>();
    public ICollection<Bill> Bills { get; set; } = new List<Bill>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
    public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
    public ICollection<UserNotificationPreference> NotificationPreferences { get; set; } = new List<UserNotificationPreference>();

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
