namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Layer 2 UNLOGGED PostgreSQL cache entry mapped to "data_combination_cache".
/// Keyed by (Service, CanonicalSourcesKey, EtDate, TimeSlot, PromptHash).
/// </summary>
public sealed class CombinationCacheEntry
{
    public string Service { get; set; } = string.Empty;

    public string CanonicalSourcesKey { get; set; } = string.Empty;

    public DateOnly EtDate { get; set; }

    public string TimeSlot { get; set; } = string.Empty;

    public string PromptHash { get; set; } = string.Empty;

    public CacheGateStatus Status { get; set; } = CacheGateStatus.Pending;

    public bool IsDegraded { get; set; }

    public string? ReportJson { get; set; }

    public string? OwnerWorkerId { get; set; }

    public int AttemptCount { get; set; }

    public DateTimeOffset? LockedUntilUtc { get; set; }

    public DateTimeOffset? RetryAfterUtc { get; set; }

    public DateTimeOffset ExpiresAtUtc { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}
