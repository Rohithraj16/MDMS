using Microsoft.Extensions.Configuration;

namespace MDMS.Infrastructure.Email;

public sealed class SmtpEmailSettings
{
    public const string SectionName = "Email:Smtp";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public bool? Secure { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string SenderEmail { get; set; } = string.Empty;
    public string SenderName { get; set; } = "MDMS";

    public static SmtpEmailSettings Load(IConfiguration configuration)
    {
        var smtpSection = configuration.GetSection(SectionName);

        var host = FirstNonEmpty(configuration["SMTP_HOST"], smtpSection["Host"]);
        var portRaw = FirstNonEmpty(configuration["SMTP_PORT"], smtpSection["Port"]);
        var port = int.TryParse(portRaw, out var parsedPort) ? parsedPort : 0;
        var secureRaw = FirstNonEmpty(configuration["SMTP_SECURE"], smtpSection["Secure"]);
        bool? secure = bool.TryParse(secureRaw, out var parsedSecure) ? parsedSecure : null;
        var username = FirstNonEmpty(configuration["SMTP_USER"], smtpSection["Username"]);
        var password = FirstNonEmpty(configuration["SMTP_PASS"], smtpSection["Password"]);
        var rawFrom = FirstNonEmpty(configuration["MAIL_FROM"], smtpSection["SenderEmail"]);

        var (senderName, senderEmail) = ParseMailbox(rawFrom);

        return new SmtpEmailSettings
        {
            Host = host,
            Port = port,
            Secure = secure,
            Username = username,
            Password = password,
            SenderEmail = senderEmail,
            SenderName = senderName
        };
    }

    public static bool IsConfigured(IConfiguration configuration)
    {
        var settings = Load(configuration);
        return !string.IsNullOrWhiteSpace(settings.Host)
            && settings.Port is >= 1 and <= 65535
            && !string.IsNullOrWhiteSpace(settings.SenderEmail);
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host))
            throw new InvalidOperationException("SMTP_HOST (or Email:Smtp:Host) must be configured.");
        if (Port is < 1 or > 65535)
            throw new InvalidOperationException("SMTP_PORT (or Email:Smtp:Port) must be between 1 and 65535.");
        if (string.IsNullOrWhiteSpace(SenderEmail))
            throw new InvalidOperationException("MAIL_FROM (or Email:Smtp:SenderEmail) must be configured.");
        if (!string.IsNullOrWhiteSpace(Username) && string.IsNullOrWhiteSpace(Password))
            throw new InvalidOperationException("SMTP_PASS must be configured when SMTP_USER is provided.");
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }
        return string.Empty;
    }

    private static (string Name, string Email) ParseMailbox(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return ("MDMS", string.Empty);

        var openAngle = raw.IndexOf('<');
        var closeAngle = raw.IndexOf('>');
        if (openAngle >= 0 && closeAngle > openAngle)
        {
            var name = raw[..openAngle].Trim().Trim('"');
            var email = raw[(openAngle + 1)..closeAngle].Trim();
            return (string.IsNullOrWhiteSpace(name) ? "MDMS" : name, email);
        }

        return ("MDMS", raw.Trim());
    }
}
