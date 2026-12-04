using MDMS.Domain.Enums;

namespace MDMS.Application.Notifications;

public sealed record NotificationDto(
    Guid Id,
    NotificationType Type,
    string Message,
    bool IsRead,
    DateTimeOffset CreatedAt);

public sealed record NotificationTypePreferenceDto(NotificationType Type, bool IsEnabled);

public sealed record NotificationPreferencesDto(
    Guid UserId,
    IReadOnlyList<NotificationTypePreferenceDto> Preferences);
