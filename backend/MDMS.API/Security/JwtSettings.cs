namespace MDMS.API.Security;

public sealed class JwtSettings
{
    public const string SectionName = "Authentication:Jwt";

    public string Secret { get; init; } = string.Empty;
    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;
    public int ExpiryMinutes { get; init; }

    public static JwtSettings Load(IConfiguration configuration)
    {
        var settings = configuration.GetSection(SectionName).Get<JwtSettings>()
            ?? throw new InvalidOperationException($"{SectionName} configuration is required.");

        if (string.IsNullOrWhiteSpace(settings.Secret)
            || System.Text.Encoding.UTF8.GetByteCount(settings.Secret) < 32)
        {
            throw new InvalidOperationException($"{SectionName}:Secret must be configured with at least 32 UTF-8 bytes.");
        }

        if (string.IsNullOrWhiteSpace(settings.Issuer))
        {
            throw new InvalidOperationException($"{SectionName}:Issuer must be configured.");
        }

        if (string.IsNullOrWhiteSpace(settings.Audience))
        {
            throw new InvalidOperationException($"{SectionName}:Audience must be configured.");
        }

        if (settings.ExpiryMinutes <= 0)
        {
            throw new InvalidOperationException($"{SectionName}:ExpiryMinutes must be greater than zero.");
        }

        return settings;
    }
}
