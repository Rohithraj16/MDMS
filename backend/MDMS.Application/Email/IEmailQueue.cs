namespace MDMS.Application.Email;

public interface IEmailQueue
{
    bool TryEnqueue(string to, string subject, string htmlBody);
}
