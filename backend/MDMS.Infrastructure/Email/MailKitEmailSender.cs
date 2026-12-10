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
    public Task SendEmailAsync(
        string to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default) =>
        SendEmailAsync(to, subject, htmlBody, textBody: null, cancellationToken);

    public async Task SendEmailAsync(
        string to,
        string subject,
        string htmlBody,
        string? textBody,
        CancellationToken cancellationToken = default)
    {
        var settings = SmtpEmailSettings.Load(configuration);

        if (environment.IsDevelopment() && IsMissingRequiredConfiguration(settings))
        {
            logger.LogInformation("Email skipped because SMTP is not configured.");
            return;
        }

        settings.Validate();

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(settings.SenderName, settings.SenderEmail));
            message.To.Add(MailboxAddress.Parse(to));
            message.Subject = subject;

            var bodyBuilder = new BodyBuilder
            {
                HtmlBody = htmlBody,
                TextBody = string.IsNullOrWhiteSpace(textBody) ? null : textBody
            };
            message.Body = bodyBuilder.ToMessageBody();

            var securityOptions = ResolveSecurityOptions(settings);

            using var client = new SmtpClient();
            await client.ConnectAsync(
                settings.Host,
                settings.Port,
                securityOptions,
                cancellationToken);

            if (!string.IsNullOrWhiteSpace(settings.Username))
            {
                await client.AuthenticateAsync(
                    settings.Username,
                    settings.Password,
                    cancellationToken);
            }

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

    private static SecureSocketOptions ResolveSecurityOptions(SmtpEmailSettings settings)
    {
        if (settings.Secure.HasValue)
        {
            if (!settings.Secure.Value)
                return SecureSocketOptions.None;

            return settings.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;
        }

        return settings.Port switch
        {
            465 => SecureSocketOptions.SslOnConnect,
            587 => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.Auto
        };
    }

    private static bool IsMissingRequiredConfiguration(SmtpEmailSettings settings) =>
        string.IsNullOrWhiteSpace(settings.Host)
        || settings.Port is < 1 or > 65535
        || string.IsNullOrWhiteSpace(settings.SenderEmail);
}
