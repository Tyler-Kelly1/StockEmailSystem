using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Scheduler.Configuration;

namespace StockEmailSystem.Scheduler.Services;

/// <summary>
/// Control-Plane Cache Control .NET housekeeping service executing bounded-batch TTL pruning,
/// stale PENDING lease reclamation, SENT raw_mime body stripping (retaining history metadata),
/// and missed release grace-window transitions.
/// </summary>
public sealed class CacheControlService : ICacheControlService
{
    private const int MaxBatchesPerCycle = 500;

    private readonly IDistributedDataCache _distributedCache;
    private readonly IEmailQueueRepository _emailQueueRepository;
    private readonly SchedulerOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CacheControlService> _logger;

    public CacheControlService(
        IDistributedDataCache distributedCache,
        IEmailQueueRepository emailQueueRepository,
        IOptions<SchedulerOptions> options,
        TimeProvider timeProvider,
        ILogger<CacheControlService> logger)
    {
        _distributedCache = distributedCache;
        _emailQueueRepository = emailQueueRepository;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<CacheControlCleanupSummary> RunCleanupCycleAsync(CancellationToken cancellationToken = default)
    {
        var batchSize = Math.Clamp(_options.CacheCleanupBatchSize, 10, 10_000);
        var retentionDays = Math.Clamp(_options.SentMimeRetentionDays, 1, 365);
        var nowUtc = _timeProvider.GetUtcNow();
        var mimeCutoffUtc = nowUtc.AddDays(-retentionDays);

        var rawDeleted = await RunBatchedLoopAsync(
            ct => _distributedCache.DeleteExpiredRawBatchAsync(batchSize, ct),
            batchSize,
            cancellationToken);

        var combinationDeleted = await RunBatchedLoopAsync(
            ct => _distributedCache.DeleteExpiredCombinationBatchAsync(batchSize, ct),
            batchSize,
            cancellationToken);

        var reclaimed = await _distributedCache.ReclaimStalePendingLeasesAsync(cancellationToken);

        var mimeStripped = await RunBatchedLoopAsync(
            ct => _emailQueueRepository.StripExpiredSentMimeBodiesAsync(mimeCutoffUtc, batchSize, ct),
            batchSize,
            cancellationToken);

        var missedWindows = await _emailQueueRepository.MarkExpiredGraceWindowsAsMissedAsync(nowUtc, cancellationToken);

        var summary = new CacheControlCleanupSummary(
            RawRowsDeleted: rawDeleted,
            CombinationRowsDeleted: combinationDeleted,
            RawPendingReclaimed: reclaimed.RawReclaimedCount,
            CombinationPendingReclaimed: reclaimed.CombinationReclaimedCount,
            SentMimeBodiesStripped: mimeStripped,
            MissedWindowsMarked: missedWindows);

        _logger.LogInformation(
            "[Cache Control] Cleanup cycle finished: RawDeleted={RawDeleted}, ComboDeleted={ComboDeleted}, RawReclaimed={RawReclaimed}, ComboReclaimed={ComboReclaimed}, MimeStripped={MimeStripped}, MissedWindows={MissedWindows}.",
            summary.RawRowsDeleted,
            summary.CombinationRowsDeleted,
            summary.RawPendingReclaimed,
            summary.CombinationPendingReclaimed,
            summary.SentMimeBodiesStripped,
            summary.MissedWindowsMarked);

        return summary;
    }

    private static async Task<int> RunBatchedLoopAsync(
        Func<CancellationToken, Task<int>> batchAction,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var total = 0;
        for (var i = 0; i < MaxBatchesPerCycle; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var affected = await batchAction(cancellationToken);
            total += affected;
            if (affected < batchSize)
            {
                break;
            }
        }

        return total;
    }
}
