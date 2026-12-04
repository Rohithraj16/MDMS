using System.Globalization;
using MDMS.Application.Notifications;
using MDMS.Application.Settings;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class SettingsQueries(ApplicationDbContext dbContext) : ISettingsQueries
{
    private static readonly string[] UnsupportedZoneFields =
    [
        "lowConsumption",
        "abnormalReadingFrequency",
        "inactiveMeterDuration",
        "channelToggles"
    ];

    private static readonly string[] UnsupportedEnterpriseFields =
    [
        "dataRetentionPeriod",
        "autoLogoutMinutes",
        "auditLogRetention",
        "timeZone",
        "defaultLanguage",
        "notificationDefaults"
    ];

    public async Task<ZoneSettingsDto?> GetZoneSettingsAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default)
    {
        var settings = await dbContext.ZoneSettings.AsNoTracking()
            .Where(setting => setting.ZoneId == zoneId)
            .Select(setting => new { setting.Key, setting.Value })
            .ToListAsync(cancellationToken);
        if (settings.Count == 0)
            return null;

        var values = settings.ToDictionary(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal);
        decimal? highConsumption = null;
        bool? alertNotificationsEnabled = null;
        TariffCategory? defaultTariffCategory = null;

        if (values.TryGetValue("HighConsumptionThreshold", out var highConsumptionValue))
            highConsumption = decimal.Parse(highConsumptionValue, NumberStyles.Number, CultureInfo.InvariantCulture);
        if (values.TryGetValue("AlertNotificationsEnabled", out var alertNotificationsValue))
            alertNotificationsEnabled = bool.Parse(alertNotificationsValue);
        if (values.TryGetValue("DefaultTariffCategory", out var tariffValue))
        {
            if (!Enum.TryParse<TariffCategory>(tariffValue, ignoreCase: false, out var tariffCategory) ||
                !Enum.IsDefined(tariffCategory))
                throw new InvalidDataException("DefaultTariffCategory contains an unsupported tariff category.");
            defaultTariffCategory = tariffCategory;
        }

        return new ZoneSettingsDto(
            highConsumption,
            alertNotificationsEnabled,
            defaultTariffCategory,
            UnsupportedZoneFields);
    }

    public async Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        var settings = await dbContext.EnterpriseSettings.AsNoTracking()
            .Select(setting => new { setting.Key, setting.Value })
            .ToListAsync(cancellationToken);
        if (settings.Count == 0)
            return null;

        var currency = settings
            .Where(setting => setting.Key == "BillingCurrency")
            .Select(setting => setting.Value)
            .SingleOrDefault();

        return new EnterpriseSettingsDto(currency, UnsupportedEnterpriseFields);
    }

    public async Task<NotificationPreferencesDto?> GetNotificationPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var preferences = await dbContext.UserNotificationPreferences.AsNoTracking()
            .Where(preference => preference.UserId == userId)
            .OrderBy(preference => preference.Type)
            .Select(preference => new NotificationTypePreferenceDto(preference.Type, preference.IsEnabled))
            .ToListAsync(cancellationToken);
        if (preferences.Count == 0)
            return null;

        return new NotificationPreferencesDto(userId, preferences);
    }
}
