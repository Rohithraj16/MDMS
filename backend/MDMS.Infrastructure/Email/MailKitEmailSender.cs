using MDMS.Application.Email;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using System.Net;
using System.Text.RegularExpressions;

namespace MDMS.Infrastructure.Email;

public sealed class MailKitEmailSender(
    IOptions<SmtpEmailSettings> options,
    IHostEnvironment environment,
    ILogger<MailKitEmailSender> logger) : IEmailSender
{
    public async Task SendEmailAsync(
        string to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default)
    {
        var settings = options.Value;

        if (environment.IsDevelopment() && IsMissingConfiguration(settings))
        {
            logger.LogInformation("Email skipped because SMTP is not configured.");
            return;
        }

        settings.Validate();

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(settings.FromName, settings.SenderEmail));
            message.To.Add(MailboxAddress.Parse(to));
            message.Subject = subject;
            var plainText = WebUtility.HtmlDecode(Regex.Replace(htmlBody, "<[^>]+>", " "));
            var link = Regex.Match(htmlBody, @"href=""([^""]+)""", RegexOptions.IgnoreCase);
            if (link.Success)
                plainText += Environment.NewLine + WebUtility.HtmlDecode(link.Groups[1].Value);
            message.Body = new BodyBuilder
            {
                HtmlBody = htmlBody,
                TextBody = plainText
            }.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(
                settings.Host,
                settings.Port,
                settings.UseSsl
                    ? SecureSocketOptions.SslOnConnect
                    : settings.StartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None,
                cancellationToken);
            if (!string.IsNullOrWhiteSpace(settings.Username))
                await client.AuthenticateAsync(settings.Username, settings.Password, cancellationToken);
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

    private static bool IsMissingConfiguration(SmtpEmailSettings settings) =>
        string.IsNullOrWhiteSpace(settings.Host)
        || settings.Port == 0
        || string.IsNullOrWhiteSpace(settings.SenderEmail);
}
