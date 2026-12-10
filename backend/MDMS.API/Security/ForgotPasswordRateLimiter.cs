using System.Collections.Concurrent;

namespace MDMS.API.Security;

public interface IForgotPasswordEmailRateLimiter
{
    bool TryAcquire(string email);
}

public sealed class ForgotPasswordEmailRateLimiter : IForgotPasswordEmailRateLimiter
{
    private readonly int _permitLimit;
    private readonly TimeSpan _window;
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _buckets = new(StringComparer.Ordinal);

    public ForgotPasswordEmailRateLimiter(IConfiguration configuration, TimeProvider clock)
    {
        _permitLimit = configuration.GetValue("RateLimiting:ForgotPasswordEmailLimit", 3);
        var windowMinutes = configuration.GetValue("RateLimiting:ForgotPasswordWindowMinutes", 15);
        _window = TimeSpan.FromMinutes(windowMinutes > 0 ? windowMinutes : 15);
        _clock = clock;
    }

    public bool TryAcquire(string email)
    {
        if (_permitLimit <= 0)
            return true;

        var key = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(key))
            return true;

        var now = _clock.GetUtcNow();
        var queue = _buckets.GetOrAdd(key, _ => new Queue<DateTimeOffset>());

        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() >= _window)
            {
                queue.Dequeue();
            }

            if (queue.Count >= _permitLimit)
            {
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }
}
