namespace MDMS.Application.Email;

public interface IEmailService
{
    Task SendAsync(
        string to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default);

    Task SendCredentialsAsync(
        string to,
        string loginEmail,
        string password,
        CancellationToken cancellationToken = default);
}
