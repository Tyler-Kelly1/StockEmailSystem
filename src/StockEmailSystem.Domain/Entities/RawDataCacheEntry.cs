namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Layer 1 UNLOGGED PostgreSQL cache entry mapped to "raw_data_cache".
/// Keyed by (DataSource, Service, EtDate, TimeSlot).
/// </summary>
public sealed class RawDataCacheEntry
{
    public string DataSource { get; set; } = string.Empty;

    public string Service { get; set; } = string.Empty;

    public DateOnly EtDate { get; set; }

    public string TimeSlot { get; set; } = string.Empty;

    public CacheGateStatus Status { get; set; } = CacheGateStatus.Pending;

    public string? PayloadJson { get; set; }

    public string? OwnerWorkerId { get; set; }

    public int AttemptCount { get; set; }

    public DateTimeOffset? LockedUntilUtc { get; set; }

    public DateTimeOffset? RetryAfterUtc { get; set; }

    public DateTimeOffset ExpiresAtUtc { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}
