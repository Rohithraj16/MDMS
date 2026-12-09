using System.Globalization;
using System.Net.Mail;
using MDMS.Application.Common;
using MDMS.Application.Notifications;
using MDMS.Application.Settings;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class SettingsQueries(
    ApplicationDbContext dbContext,
    TimeProvider timeProvider) : ISettingsQueries
{
    public SettingsQueries(ApplicationDbContext dbContext)
        : this(dbContext, TimeProvider.System)
    {
    }

    private static readonly HashSet<string> AllowedCurrencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "INR", "USD", "AED"
    };

    private static readonly HashSet<string> AllowedTimeZones = new(StringComparer.Ordinal)
    {
        "Asia/Kolkata", "UTC", "Asia/Dubai", "Europe/London"
    };

    private static readonly HashSet<string> AllowedLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "en", "hi", "te"
    };

    private static readonly HashSet<string> AllowedDateFormats = new(StringComparer.Ordinal)
    {
        "dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd"
    };

    public async Task<ZoneSettingsDto?> GetZoneSettingsAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.Zones.AsNoTracking().AnyAsync(z => z.Id == zoneId, cancellationToken))
            return null;

        var settings = await dbContext.ZoneSettings.AsNoTracking()
            .Where(setting => setting.ZoneId == zoneId)
            .Select(setting => new { setting.Key, setting.Value })
            .ToListAsync(cancellationToken);

        var values = settings.ToDictionary(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal);
        decimal highConsumption = 100m;
        decimal lowConsumption = 1m;
        var abnormalReadingFrequencyMinutes = 180;
        var inactiveMeterDays = 3;
        decimal lowVoltage = 200m;
        decimal highVoltage = 250m;
        bool alertNotificationsEnabled = true;
        bool emailEnabled = true;
        bool smsEnabled = false;
        bool inAppEnabled = true;
        TariffCategory defaultTariffCategory = TariffCategory.Residential;

        if (values.TryGetValue("HighConsumptionThreshold", out var highConsumptionValue) &&
            decimal.TryParse(highConsumptionValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedHigh))
            highConsumption = parsedHigh;
        if (values.TryGetValue("LowConsumptionThresholdKwh", out var lowConsumptionValue) &&
            decimal.TryParse(lowConsumptionValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedLowConsumption))
            lowConsumption = parsedLowConsumption;
        if (values.TryGetValue("AbnormalReadingFrequencyMinutes", out var abnormalFrequencyValue) &&
            int.TryParse(abnormalFrequencyValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedAbnormalFrequency))
            abnormalReadingFrequencyMinutes = parsedAbnormalFrequency;
        if (values.TryGetValue("InactiveMeterDays", out var inactiveDaysValue) &&
            int.TryParse(inactiveDaysValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedInactiveDays))
            inactiveMeterDays = parsedInactiveDays;

        if (values.TryGetValue("LowVoltageThresholdVolts", out var lowVoltageValue) &&
            decimal.TryParse(lowVoltageValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedLowV))
            lowVoltage = parsedLowV;

        if (values.TryGetValue("HighVoltageThresholdVolts", out var highVoltageValue) &&
            decimal.TryParse(highVoltageValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedHighV))
            highVoltage = parsedHighV;

        if (values.TryGetValue("AlertNotificationsEnabled", out var alertNotificationsValue) &&
            bool.TryParse(alertNotificationsValue, out var parsedAlerts))
            alertNotificationsEnabled = parsedAlerts;

        emailEnabled = values.TryGetValue("EmailNotificationsEnabled", out var emailVal) && bool.TryParse(emailVal, out var parsedEmail)
            ? parsedEmail
            : alertNotificationsEnabled;
        smsEnabled = values.TryGetValue("SmsNotificationsEnabled", out var smsVal) && bool.TryParse(smsVal, out var parsedSms)
            ? parsedSms
            : false;
        inAppEnabled = values.TryGetValue("InAppNotificationsEnabled", out var inAppVal) && bool.TryParse(inAppVal, out var parsedInApp)
            ? parsedInApp
            : alertNotificationsEnabled;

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
            Array.Empty<string>(),
            zoneId,
            lowVoltage,
            highVoltage,
            emailEnabled,
            smsEnabled,
            inAppEnabled,
            lowConsumption,
            abnormalReadingFrequencyMinutes,
            inactiveMeterDays);
    }

    public async Task<ZoneSettingsDto?> UpdateZoneSettingsAsync(
        Guid zoneId,
        UpdateZoneSettingsRequest request,
        Guid? actorUserId,
        CancellationToken cancellationToken = default)
    {
        if (request.HighConsumptionThresholdKwh is <= 0m or > 1_000_000m)
            throw new InvalidPagedQueryException("highConsumptionThresholdKwh", "High consumption threshold must be between 0.01 and 1,000,000 kWh.");
        if (request.LowConsumptionThresholdKwh < 0m || request.LowConsumptionThresholdKwh >= request.HighConsumptionThresholdKwh)
            throw new InvalidPagedQueryException("lowConsumptionThresholdKwh", "Low consumption threshold must be non-negative and less than the high threshold.");
        if (request.AbnormalReadingFrequencyMinutes is < 1 or > 43_200)
            throw new InvalidPagedQueryException("abnormalReadingFrequencyMinutes", "Reading frequency must be between 1 and 43,200 minutes.");
        if (request.InactiveMeterDays is < 1 or > 365)
            throw new InvalidPagedQueryException("inactiveMeterDays", "Inactive meter duration must be between 1 and 365 days.");
        if (request.LowVoltageThresholdVolts is <= 0m or > 100_000m)
            throw new InvalidPagedQueryException("lowVoltageThresholdVolts", "Low voltage threshold must be positive.");
        if (request.HighVoltageThresholdVolts <= request.LowVoltageThresholdVolts || request.HighVoltageThresholdVolts > 100_000m)
            throw new InvalidPagedQueryException("highVoltageThresholdVolts", "High voltage threshold must exceed the low voltage threshold.");
        if (request.DefaultTariffCategory.HasValue && !Enum.IsDefined(request.DefaultTariffCategory.Value))
            throw new InvalidPagedQueryException("defaultTariffCategory", "Invalid default tariff category.");

        if (!await dbContext.Zones.AsNoTracking().AnyAsync(z => z.Id == zoneId, cancellationToken))
            return null;

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var existing = await dbContext.ZoneSettings
            .Where(s => s.ZoneId == zoneId)
            .ToDictionaryAsync(s => s.Key, StringComparer.Ordinal, cancellationToken);

        var alertEnabled = request.EmailNotificationsEnabled || request.SmsNotificationsEnabled || request.InAppNotificationsEnabled;
        var updates = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["HighConsumptionThreshold"] = request.HighConsumptionThresholdKwh.ToString(CultureInfo.InvariantCulture),
            ["LowConsumptionThresholdKwh"] = request.LowConsumptionThresholdKwh.ToString(CultureInfo.InvariantCulture),
            ["AbnormalReadingFrequencyMinutes"] = request.AbnormalReadingFrequencyMinutes.ToString(CultureInfo.InvariantCulture),
            ["InactiveMeterDays"] = request.InactiveMeterDays.ToString(CultureInfo.InvariantCulture),
            ["LowVoltageThresholdVolts"] = request.LowVoltageThresholdVolts.ToString(CultureInfo.InvariantCulture),
            ["HighVoltageThresholdVolts"] = request.HighVoltageThresholdVolts.ToString(CultureInfo.InvariantCulture),
            ["EmailNotificationsEnabled"] = request.EmailNotificationsEnabled ? "true" : "false",
            ["SmsNotificationsEnabled"] = request.SmsNotificationsEnabled ? "true" : "false",
            ["InAppNotificationsEnabled"] = request.InAppNotificationsEnabled ? "true" : "false",
            ["AlertNotificationsEnabled"] = alertEnabled ? "true" : "false"
        };
        if (request.DefaultTariffCategory.HasValue)
        {
            updates["DefaultTariffCategory"] = request.DefaultTariffCategory.Value.ToString();
        }
        else if (existing.TryGetValue("DefaultTariffCategory", out var removedTariff))
        {
            dbContext.ZoneSettings.Remove(removedTariff);
        }

        foreach (var (key, value) in updates)
        {
            if (existing.TryGetValue(key, out var entity))
            {
                entity.Value = value;
            }
            else
            {
                dbContext.ZoneSettings.Add(new ZoneSettings
                {
                    ZoneId = zoneId,
                    Key = key,
                    Value = value
                });
            }
        }

        if (actorUserId is Guid actorId)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "Updated",
                Resource = $"ZoneSettings:{zoneId}",
                Status = AuditLogStatus.Success,
                Timestamp = timeProvider.GetUtcNow()
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetZoneSettingsAsync(zoneId, cancellationToken);
    }

    public async Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        var settings = await dbContext.EnterpriseSettings.AsNoTracking()
            .Select(setting => new { setting.Key, setting.Value })
            .ToListAsync(cancellationToken);
        if (settings.Count == 0)
            return null;

        var values = settings.ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        return new EnterpriseSettingsDto(
            values.GetValueOrDefault("BillingCurrency", "INR"),
            Array.Empty<string>(),
            values.GetValueOrDefault("OrganizationName", "MDMS Demo Enterprise"),
            values.GetValueOrDefault("SupportEmail", "support@mdms.example.test"),
            ParseIntOrDefault(values, "DataRetentionDays", 365),
            ParseIntOrDefault(values, "AutoLogoutMinutes", 30),
            ParseIntOrDefault(values, "AuditLogRetentionDays", 365),
            values.GetValueOrDefault("TimeZone", "Asia/Kolkata"),
            values.GetValueOrDefault("DefaultLanguage", "en"),
            ParseBoolOrDefault(values, "EmailNotificationsEnabled", true),
            ParseBoolOrDefault(values, "CriticalAlertsEnabled", true),
            ParseBoolOrDefault(values, "WeeklyReportsEnabled", false),
            values.GetValueOrDefault("DateFormat", "dd/MM/yyyy"));
    }

    public async Task<EnterpriseSettingsDto?> GetClientPolicyAsync(CancellationToken cancellationToken = default) =>
        await GetEnterpriseSettingsAsync(cancellationToken) ?? new EnterpriseSettingsDto(
            "INR", Array.Empty<string>(), "MDMS Demo Enterprise", "support@mdms.example.test",
            365, 30, 365, "Asia/Kolkata", "en", true, true, false);

    public async Task<EnterpriseSettingsDto> UpdateEnterpriseSettingsAsync(
        UpdateEnterpriseSettingsRequest request,
        Guid? actorUserId,
        CancellationToken cancellationToken = default)
    {
        var currency = (request.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (!AllowedCurrencies.Contains(currency))
            throw new InvalidPagedQueryException("currency", "currency must be one of: INR, USD, AED.");
        if (request.DataRetentionDays is < 30 or > 3650)
            throw new InvalidPagedQueryException("dataRetentionDays", "Data retention must be between 30 and 3650 days.");
        if (request.AutoLogoutMinutes is < 5 or > 1440)
            throw new InvalidPagedQueryException("autoLogoutMinutes", "Auto logout must be between 5 and 1440 minutes.");
        if (request.AuditLogRetentionDays is < 30 or > 3650)
            throw new InvalidPagedQueryException("auditLogRetentionDays", "Audit log retention must be between 30 and 3650 days.");

        var timeZone = (request.TimeZone ?? string.Empty).Trim();
        if (!AllowedTimeZones.Contains(timeZone))
            throw new InvalidPagedQueryException("timeZone", "Unsupported timeZone.");

        var language = (request.DefaultLanguage ?? string.Empty).Trim().ToLowerInvariant();
        if (!AllowedLanguages.Contains(language))
            throw new InvalidPagedQueryException("defaultLanguage", "defaultLanguage must be one of: en, hi, te.");

        var dateFormat = string.IsNullOrWhiteSpace(request.DateFormat) ? "dd/MM/yyyy" : request.DateFormat.Trim();
        if (!AllowedDateFormats.Contains(dateFormat))
            throw new InvalidPagedQueryException("dateFormat", "dateFormat must be one of: dd/MM/yyyy, MM/dd/yyyy, yyyy-MM-dd.");

        if (!string.IsNullOrWhiteSpace(request.OrganizationName) && request.OrganizationName.Trim().Length > 200)
            throw new InvalidPagedQueryException("organizationName", "Organization name cannot exceed 200 characters.");
        if (!string.IsNullOrWhiteSpace(request.SupportEmail))
        {
            var email = request.SupportEmail.Trim();
            try
            {
                _ = new MailAddress(email);
            }
            catch
            {
                throw new InvalidPagedQueryException("supportEmail", "supportEmail must be a valid email address.");
            }
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var existing = await dbContext.EnterpriseSettings
            .ToDictionaryAsync(s => s.Key, StringComparer.Ordinal, cancellationToken);

        var updates = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["BillingCurrency"] = currency,
            ["DataRetentionDays"] = request.DataRetentionDays.ToString(CultureInfo.InvariantCulture),
            ["AutoLogoutMinutes"] = request.AutoLogoutMinutes.ToString(CultureInfo.InvariantCulture),
            ["AuditLogRetentionDays"] = request.AuditLogRetentionDays.ToString(CultureInfo.InvariantCulture),
            ["TimeZone"] = timeZone,
            ["DefaultLanguage"] = language,
            ["DateFormat"] = dateFormat,
            ["EmailNotificationsEnabled"] = request.EmailNotificationsEnabled ? "true" : "false",
            ["CriticalAlertsEnabled"] = request.CriticalAlertsEnabled ? "true" : "false",
            ["WeeklyReportsEnabled"] = request.WeeklyReportsEnabled ? "true" : "false"
        };
        if (!string.IsNullOrWhiteSpace(request.OrganizationName))
            updates["OrganizationName"] = request.OrganizationName.Trim();
        if (!string.IsNullOrWhiteSpace(request.SupportEmail))
            updates["SupportEmail"] = request.SupportEmail.Trim().ToLowerInvariant();

        foreach (var (key, value) in updates)
        {
            if (existing.TryGetValue(key, out var entity))
            {
                entity.Value = value;
            }
            else
            {
                dbContext.EnterpriseSettings.Add(new EnterpriseSettings
                {
                    Key = key,
                    Value = value
                });
            }
        }

        if (actorUserId is Guid actorId)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "Updated",
                Resource = "EnterpriseSettings",
                Status = AuditLogStatus.Success,
                Timestamp = timeProvider.GetUtcNow()
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (await GetEnterpriseSettingsAsync(cancellationToken))!;
    }

    public async Task<NotificationPreferencesDto?> GetNotificationPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.DomainUsers.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.EmailNotificationsEnabled, u.SmsNotificationsEnabled })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
            return null;

        var preferences = await dbContext.UserNotificationPreferences.AsNoTracking()
            .Where(preference => preference.UserId == userId)
            .OrderBy(preference => preference.Type)
            .Select(preference => new NotificationTypePreferenceDto(preference.Type, preference.IsEnabled))
            .ToListAsync(cancellationToken);

        return new NotificationPreferencesDto(
            userId,
            preferences,
            user.EmailNotificationsEnabled,
            user.SmsNotificationsEnabled);
    }

    public async Task<NotificationPreferencesDto?> UpdateNotificationPreferencesAsync(
        Guid userId,
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Preferences is not null &&
            request.Preferences.Any(p => !Enum.IsDefined(p.Type)))
        {
            throw new InvalidPagedQueryException("preferences", "preferences contains an unsupported notification type.");
        }

        var user = await dbContext.DomainUsers
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return null;

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        user.EmailNotificationsEnabled = request.EmailEnabled;
        user.SmsNotificationsEnabled = request.SmsEnabled;

        if (request.Preferences is { Count: > 0 })
        {
            var existing = await dbContext.UserNotificationPreferences
                .Where(p => p.UserId == userId)
                .ToDictionaryAsync(p => p.Type, cancellationToken);

            foreach (var pref in request.Preferences)
            {
                if (existing.TryGetValue(pref.Type, out var entity))
                {
                    entity.IsEnabled = pref.IsEnabled;
                }
                else
                {
                    dbContext.UserNotificationPreferences.Add(new UserNotificationPreference
                    {
                        UserId = userId,
                        Type = pref.Type,
                        IsEnabled = pref.IsEnabled
                    });
                }
            }
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Updated",
            Resource = "NotificationPreferences",
            Status = AuditLogStatus.Success,
            Timestamp = timeProvider.GetUtcNow()
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetNotificationPreferencesAsync(userId, cancellationToken);
    }

    private static int ParseIntOrDefault(Dictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    private static bool ParseBoolOrDefault(Dictionary<string, string> values, string key, bool fallback) =>
        values.TryGetValue(key, out var raw) && bool.TryParse(raw, out var parsed)
            ? parsed
            : fallback;
}
