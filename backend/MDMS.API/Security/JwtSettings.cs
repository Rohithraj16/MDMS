namespace MDMS.API.Security;

public sealed class JwtSettings
{
    public const string SectionName = "Authentication:Jwt";

    public string Key { get; init; } = string.Empty;
    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;
    public int AccessTokenMinutes { get; init; }
    public int RememberMeDays { get; init; } = 7;

    public static JwtSettings Load(IConfiguration configuration)
    {
        var settings = configuration.GetSection(SectionName).Get<JwtSettings>()
            ?? throw new InvalidOperationException($"{SectionName} configuration is required.");

        if (string.IsNullOrWhiteSpace(settings.Key) || settings.Key.Length < 32)
        {
            throw new InvalidOperationException($"{SectionName}:Key must be configured with at least 32 characters.");
        }

        if (string.IsNullOrWhiteSpace(settings.Issuer))
        {
            throw new InvalidOperationException($"{SectionName}:Issuer must be configured.");
        }

        if (string.IsNullOrWhiteSpace(settings.Audience))
        {
            throw new InvalidOperationException($"{SectionName}:Audience must be configured.");
        }

        if (settings.AccessTokenMinutes <= 0)
        {
            throw new InvalidOperationException($"{SectionName}:AccessTokenMinutes must be greater than zero.");
        }

        if (settings.RememberMeDays <= 0)
        {
            throw new InvalidOperationException($"{SectionName}:RememberMeDays must be greater than zero.");
        }

        return settings;
    }
}
