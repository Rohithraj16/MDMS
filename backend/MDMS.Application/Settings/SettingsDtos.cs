using MDMS.Domain.Enums;

namespace MDMS.Application.Settings;

public sealed record ZoneSettingsDto(
    decimal? HighConsumption,
    bool? AlertNotificationsEnabled,
    TariffCategory? DefaultTariffCategory,
    IReadOnlyList<string> UnsupportedFields,
    Guid? ZoneId = null,
    decimal? LowVoltageThresholdVolts = null,
    decimal? HighVoltageThresholdVolts = null,
    bool? EmailNotificationsEnabled = null,
    bool? SmsNotificationsEnabled = null,
    bool? InAppNotificationsEnabled = null,
    decimal? LowConsumptionThresholdKwh = null,
    int? AbnormalReadingFrequencyMinutes = null,
    int? InactiveMeterDays = null);

public sealed record UpdateZoneSettingsRequest(
    Guid? ZoneId,
    decimal HighConsumptionThresholdKwh,
    decimal LowVoltageThresholdVolts,
    decimal HighVoltageThresholdVolts,
    bool EmailNotificationsEnabled,
    bool SmsNotificationsEnabled,
    bool InAppNotificationsEnabled,
    TariffCategory? DefaultTariffCategory = null,
    decimal LowConsumptionThresholdKwh = 1m,
    int AbnormalReadingFrequencyMinutes = 180,
    int InactiveMeterDays = 3);

public sealed record EnterpriseSettingsDto(
    string? Currency,
    IReadOnlyList<string> UnsupportedFields,
    string? OrganizationName = null,
    string? SupportEmail = null,
    int? DataRetentionDays = null,
    int? AutoLogoutMinutes = null,
    int? AuditLogRetentionDays = null,
    string? TimeZone = null,
    string? DefaultLanguage = null,
    bool? EmailNotificationsEnabled = null,
    bool? CriticalAlertsEnabled = null,
    bool? WeeklyReportsEnabled = null,
    string? DateFormat = null);

public sealed record UpdateEnterpriseSettingsRequest(
    string Currency,
    int DataRetentionDays,
    int AutoLogoutMinutes,
    int AuditLogRetentionDays,
    string TimeZone,
    string DefaultLanguage,
    bool EmailNotificationsEnabled,
    bool CriticalAlertsEnabled,
    bool WeeklyReportsEnabled,
    string? OrganizationName = null,
    string? SupportEmail = null,
    string? DateFormat = null);
