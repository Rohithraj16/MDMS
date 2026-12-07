namespace MDMS.Infrastructure.Email;

public sealed class SmtpEmailSettings
{
    public const string SectionName = "Email:Smtp";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string SenderEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = "MDMS";
    public bool UseSsl { get; set; }
    public bool StartTls { get; set; } = true;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host))
            throw new InvalidOperationException($"{SectionName}:Host must be configured.");
        if (Port is < 1 or > 65535)
            throw new InvalidOperationException($"{SectionName}:Port must be between 1 and 65535.");
        if (string.IsNullOrWhiteSpace(SenderEmail))
            throw new InvalidOperationException($"{SectionName}:SenderEmail must be configured.");
        if (string.IsNullOrWhiteSpace(Username) != string.IsNullOrWhiteSpace(Password))
            throw new InvalidOperationException($"{SectionName}:Username and Password must be configured together.");
    }
}
