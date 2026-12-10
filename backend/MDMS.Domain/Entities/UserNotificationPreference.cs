using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class UserNotificationPreference
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public bool IsEnabled { get; set; } = true;

    public User? User { get; set; }
}
