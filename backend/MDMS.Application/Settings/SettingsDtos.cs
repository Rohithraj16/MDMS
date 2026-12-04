using MDMS.Domain.Enums;

namespace MDMS.Application.Settings;

public sealed record ZoneSettingsDto(
    decimal? HighConsumption,
    bool? AlertNotificationsEnabled,
    TariffCategory? DefaultTariffCategory,
    IReadOnlyList<string> UnsupportedFields);

public sealed record EnterpriseSettingsDto(
    string? Currency,
    IReadOnlyList<string> UnsupportedFields);
