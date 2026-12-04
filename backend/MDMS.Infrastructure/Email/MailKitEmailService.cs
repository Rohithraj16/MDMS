using System.Net;
using MDMS.Application.Email;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace MDMS.Infrastructure.Email;

public sealed class MailKitEmailService(
    IConfiguration configuration,
    ILogger<MailKitEmailService> logger) : IEmailService
{
    public async Task SendAsync(
        string to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var smtpSection = configuration.GetSection(SmtpEmailSettings.SectionName);
            var settings = new SmtpEmailSettings
            {
                Host = smtpSection["Host"] ?? string.Empty,
                Port = int.TryParse(smtpSection["Port"], out var port) ? port : 0,
                Username = smtpSection["Username"] ?? string.Empty,
                Password = smtpSection["Password"] ?? string.Empty,
                Sender = smtpSection["Sender"] ?? string.Empty
            };
            settings.Validate();

            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(settings.Sender));
            message.To.Add(MailboxAddress.Parse(to));
            message.Subject = subject;
            message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(settings.Host, settings.Port, SecureSocketOptions.StartTls, cancellationToken);
            await client.AuthenticateAsync(settings.Username, settings.Password, cancellationToken);
            await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Email delivery failed for recipient {Recipient}.", to);
            throw;
        }
    }

    public Task SendCredentialsAsync(
        string to,
        string loginEmail,
        string password,
        CancellationToken cancellationToken = default)
    {
        var encodedEmail = WebUtility.HtmlEncode(loginEmail);
        var encodedPassword = WebUtility.HtmlEncode(password);
        var htmlBody = $"""
            <p>Your MDMS account is ready.</p>
            <p><strong>Login email:</strong> {encodedEmail}</p>
            <p><strong>Temporary password:</strong> {encodedPassword}</p>
            <p>Please sign in and change your password as soon as possible.</p>
            """;

        return SendAsync(to, "Your MDMS account credentials", htmlBody, cancellationToken);
    }
}
