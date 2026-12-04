using MDMS.Application.Notifications;

namespace MDMS.Application.Settings;

public interface ISettingsQueries
{
    Task<ZoneSettingsDto?> GetZoneSettingsAsync(Guid zoneId, CancellationToken cancellationToken = default);

    Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(CancellationToken cancellationToken = default);

    Task<NotificationPreferencesDto?> GetNotificationPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
