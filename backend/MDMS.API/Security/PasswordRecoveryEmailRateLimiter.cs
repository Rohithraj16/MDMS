using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace MDMS.API.Security;

public sealed class PasswordRecoveryEmailRateLimiter(IMemoryCache cache)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private const int PermitLimit = 3;

    public bool IsAllowed(string email)
    {
        var normalizedEmail = email.Trim().ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));
        var counter = cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Window;
            return new RequestCounter();
        })!;
        return Interlocked.Increment(ref counter.Count) <= PermitLimit;
    }

    private sealed class RequestCounter
    {
        public int Count;
    }
}
