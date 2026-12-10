namespace MDMS.Application.Email;

public interface IEmailSender
{
    Task SendEmailAsync(
        string to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default);

    Task SendEmailAsync(
        string to,
        string subject,
        string htmlBody,
        string? textBody,
        CancellationToken cancellationToken = default) =>
        SendEmailAsync(to, subject, htmlBody, cancellationToken);
}
