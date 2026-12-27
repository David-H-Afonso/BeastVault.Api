using System.Threading.RateLimiting;

namespace BeastVault.Api.Application.Services;

/// <summary>Limits attempts per account, whatever address they come from.</summary>
public sealed class LoginThrottle : IDisposable
{
    public const int AttemptsPerWindow = 10;

    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(name =>
        RateLimitPartition.GetFixedWindowLimiter(name, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = AttemptsPerWindow,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0,
        }));

    public bool TryEnter(string username)
    {
        using var lease = _limiter.AttemptAcquire(username.Trim().ToUpperInvariant());
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
