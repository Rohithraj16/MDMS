using MDMS.Application.Notifications;

namespace MDMS.Application.Settings;

public interface ISettingsQueries
{
    Task<ZoneSettingsDto?> GetZoneSettingsAsync(Guid zoneId, CancellationToken cancellationToken = default);

    Task<ZoneSettingsDto?> UpdateZoneSettingsAsync(
        Guid zoneId,
        UpdateZoneSettingsRequest request,
        Guid? actorUserId,
        CancellationToken cancellationToken = default);

    Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(CancellationToken cancellationToken = default);

    Task<EnterpriseSettingsDto?> GetClientPolicyAsync(CancellationToken cancellationToken = default);

    Task<EnterpriseSettingsDto> UpdateEnterpriseSettingsAsync(
        UpdateEnterpriseSettingsRequest request,
        Guid? actorUserId,
        CancellationToken cancellationToken = default);

    Task<NotificationPreferencesDto?> GetNotificationPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<NotificationPreferencesDto?> UpdateNotificationPreferencesAsync(
        Guid userId,
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default);
}
