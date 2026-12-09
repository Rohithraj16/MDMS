using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public NotificationChannel Channel { get; set; } = NotificationChannel.InApp;
    public string Message { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public bool IsSent { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }

    public User? User { get; set; }
}
