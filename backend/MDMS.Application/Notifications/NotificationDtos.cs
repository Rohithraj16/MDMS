using MDMS.Domain.Enums;

namespace MDMS.Application.Notifications;

public sealed record NotificationDto(
    Guid Id,
    NotificationType Type,
    string Message,
    bool IsRead,
    DateTimeOffset CreatedAt,
    MDMS.Domain.Enums.NotificationChannel Channel = MDMS.Domain.Enums.NotificationChannel.InApp,
    bool IsSent = true);

public sealed record MarkAllNotificationsReadDto(int MarkedCount);

public sealed record NotificationTypePreferenceDto(NotificationType Type, bool IsEnabled);

public sealed record NotificationPreferencesDto(
    Guid UserId,
    IReadOnlyList<NotificationTypePreferenceDto> Preferences,
    bool EmailEnabled = true,
    bool SmsEnabled = false);

public sealed record UpdateNotificationPreferencesRequest(
    bool EmailEnabled,
    bool SmsEnabled,
    IReadOnlyList<NotificationTypePreferenceDto>? Preferences = null);
