namespace StockEmailSystem.Domain.Abstractions;

public sealed record CacheControlCleanupSummary(
    int RawRowsDeleted,
    int CombinationRowsDeleted,
    int RawPendingReclaimed,
    int CombinationPendingReclaimed,
    int SentMimeBodiesStripped,
    int MissedWindowsMarked);

/// <summary>
/// Control-Plane Cache Control .NET housekeeping service for batched cache TTL pruning,
/// stale PENDING lease reclamation, missed release windows, and old SENT MIME cleanup.
/// </summary>
public interface ICacheControlService
{
    Task<CacheControlCleanupSummary> RunCleanupCycleAsync(
        CancellationToken cancellationToken = default);
}
