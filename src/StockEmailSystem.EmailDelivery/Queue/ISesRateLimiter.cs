using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using StockEmailSystem.EmailDelivery.Configuration;

namespace StockEmailSystem.EmailDelivery.Queue;

/// <summary>
/// Process-wide centralized SES send rate limiter backed by <see cref="TokenBucketRateLimiter"/>.
/// </summary>
public interface ISesRateLimiter : IDisposable
{
    ValueTask<RateLimitLease> AcquireAsync(int permitCount = 1, CancellationToken cancellationToken = default);
}

public sealed class SesTokenBucketRateLimiter : ISesRateLimiter
{
    private readonly TokenBucketRateLimiter _limiter;

    public SesTokenBucketRateLimiter(IOptions<EmailDeliveryOptions> options)
    {
        var maxPerSecond = Math.Max(1, options.Value.MaxSendsPerSecond);
        _limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = maxPerSecond,
            TokensPerPeriod = maxPerSecond,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = int.MaxValue,
            AutoReplenishment = true
        });
    }

    public ValueTask<RateLimitLease> AcquireAsync(int permitCount = 1, CancellationToken cancellationToken = default) =>
        _limiter.AcquireAsync(permitCount, cancellationToken);

    public void Dispose() => _limiter.Dispose();
}
