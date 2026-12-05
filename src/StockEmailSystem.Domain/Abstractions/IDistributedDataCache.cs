using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.Domain.Abstractions;

public enum CacheLeaseOutcomeKind
{
    Hit = 0,
    Acquired = 1,
    PendingByOther = 2,
    FailedCooldown = 3,
    Missing = 4
}

public sealed record CacheLeaseOutcome<T>(
    CacheLeaseOutcomeKind Kind,
    T? Value = default,
    string? OwnerWorkerId = null,
    DateTimeOffset? LockedUntilUtc = null,
    DateTimeOffset? RetryAfterUtc = null,
    int AttemptCount = 0,
    bool IsDegraded = false,
    string? ErrorMessage = null);

public sealed record StaleLeaseReclaimResult(
    int RawReclaimedCount,
    int CombinationReclaimedCount);

/// <summary>
/// V3 PostgreSQL two-layer distributed cache coordinated via atomic PG LOCK GATE row transitions.
/// Never holds open database transactions or advisory locks across external HTTP, LLM, or webhook calls.
/// </summary>
public interface IDistributedDataCache
{
    Task<CacheLeaseOutcome<DataSourceRawPayload>> TryAcquireRawGateAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string ownerWorkerId,
        TimeSpan leaseDuration,
        int maxAttempts = 3,
        CancellationToken cancellationToken = default);

    Task<CacheLeaseOutcome<DataSourceRawPayload>> GetRawGateStateAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);

    Task MarkRawReadyAsync(
        DataSourceRawPayload payload,
        TimeSpan ttl,
        string? ownerWorkerId = null,
        CancellationToken cancellationToken = default);

    Task MarkRawFailedAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string errorMessage,
        TimeSpan cooldownDuration,
        TimeSpan? retentionTtl = null,
        string? ownerWorkerId = null,
        CancellationToken cancellationToken = default);

    Task<bool> ExtendRawLeaseAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string ownerWorkerId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task<CacheLeaseOutcome<ServiceCombinationReport>> TryAcquireCombinationGateAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        string ownerWorkerId,
        TimeSpan leaseDuration,
        int maxAttempts = 3,
        CancellationToken cancellationToken = default);

    Task<CacheLeaseOutcome<ServiceCombinationReport>> GetCombinationGateStateAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        CancellationToken cancellationToken = default);

    Task MarkCombinationReadyAsync(
        ServiceCombinationReport report,
        TimeSpan ttl,
        bool isDegraded = false,
        string? ownerWorkerId = null,
        CancellationToken cancellationToken = default);

    Task MarkCombinationFailedAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        string errorMessage,
        TimeSpan cooldownDuration,
        TimeSpan? retentionTtl = null,
        string? ownerWorkerId = null,
        CancellationToken cancellationToken = default);

    Task ReleaseCombinationLeaseAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        string ownerWorkerId,
        CancellationToken cancellationToken = default);

    Task<int> DeleteExpiredRawBatchAsync(
        int batchSize = 1000,
        CancellationToken cancellationToken = default);

    Task<int> DeleteExpiredCombinationBatchAsync(
        int batchSize = 1000,
        CancellationToken cancellationToken = default);

    Task<StaleLeaseReclaimResult> ReclaimStalePendingLeasesAsync(
        CancellationToken cancellationToken = default);
}
