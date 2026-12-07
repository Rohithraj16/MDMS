using System.Threading.Channels;
using MDMS.Application.Email;

namespace MDMS.API.Email;

public sealed record QueuedEmail(string To, string Subject, string HtmlBody);

public sealed class BackgroundEmailQueue : IEmailQueue
{
    private readonly Channel<QueuedEmail> _channel = Channel.CreateBounded<QueuedEmail>(
        new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ChannelReader<QueuedEmail> Reader => _channel.Reader;

    public bool TryEnqueue(string to, string subject, string htmlBody) =>
        _channel.Writer.TryWrite(new QueuedEmail(to, subject, htmlBody));
}
