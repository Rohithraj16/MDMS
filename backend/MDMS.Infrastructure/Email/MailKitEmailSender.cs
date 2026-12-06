using MDMS.Application.Email;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace MDMS.Infrastructure.Email;

public sealed class MailKitEmailSender(
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<MailKitEmailSender> logger) : IEmailSender
{
    public async Task SendEmailAsync(
        string to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default)
    {
        var smtpSection = configuration.GetSection(SmtpEmailSettings.SectionName);
        var settings = new SmtpEmailSettings
        {
            Host = smtpSection["Host"] ?? string.Empty,
            Port = int.TryParse(smtpSection["Port"], out var port) ? port : 0,
            Username = smtpSection["Username"] ?? string.Empty,
            Password = smtpSection["Password"] ?? string.Empty,
            SenderEmail = smtpSection["SenderEmail"] ?? string.Empty
        };

        if (environment.IsDevelopment() && IsMissingConfiguration(smtpSection))
        {
            logger.LogInformation("Email skipped because SMTP is not configured.");
            return;
        }

        settings.Validate();

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress("MDMS", settings.SenderEmail));
            message.To.Add(MailboxAddress.Parse(to));
            message.Subject = subject;
            message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(
                settings.Host,
                settings.Port,
                SecureSocketOptions.StartTls,
                cancellationToken);
            await client.AuthenticateAsync(
                settings.Username,
                settings.Password,
                cancellationToken);
            await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                "SMTP email delivery failed ({ExceptionType}).",
                exception.GetType().Name);
            throw;
        }
    }

    private static bool IsMissingConfiguration(IConfigurationSection section) =>
        string.IsNullOrWhiteSpace(section["Host"])
        || string.IsNullOrWhiteSpace(section["Port"])
        || string.IsNullOrWhiteSpace(section["SenderEmail"])
        || string.IsNullOrWhiteSpace(section["Username"])
        || string.IsNullOrWhiteSpace(section["Password"]);
}
