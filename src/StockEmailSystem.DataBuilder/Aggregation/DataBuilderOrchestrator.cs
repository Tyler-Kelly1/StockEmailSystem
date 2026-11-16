using Microsoft.Extensions.Logging;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.DataBuilder.Aggregation;

/// <summary>
/// Aggregates Path 1st (Data Source Cache hits) and Path 2nd (signaled cache completions)
/// for each ScheduleExecutionResult and dispatches modular DigestEmailPayloads to EmailFactory.
/// </summary>
public sealed class DataBuilderOrchestrator : IDataBuilderOrchestrator
{
    private readonly IDataSourceCache _dataSourceCache;
    private readonly IDigestExecutionStore _executionStore;
    private readonly IEmailFactoryOrchestrator _emailFactoryOrchestrator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DataBuilderOrchestrator> _logger;

    public DataBuilderOrchestrator(
        IDataSourceCache dataSourceCache,
        IDigestExecutionStore executionStore,
        IEmailFactoryOrchestrator emailFactoryOrchestrator,
        TimeProvider timeProvider,
        ILogger<DataBuilderOrchestrator> logger)
    {
        _dataSourceCache = dataSourceCache;
        _executionStore = executionStore;
        _emailFactoryOrchestrator = emailFactoryOrchestrator;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task InitializeScheduleAsync(
        ScheduleExecutionResult executionResult,
        CancellationToken cancellationToken = default)
    {
        _executionStore.RegisterSchedule(executionResult);

        IReadOnlyList<ServiceCombinationReport> cachedReports = [];
        if (executionResult.FirstPathCachedSelections.Count > 0)
        {
            _logger.LogInformation(
                "[DataBuilder - Path 1st] Pulling {Count} cached combination report(s) from Data Source Cache for CorrelationId {CorrelationId}.",
                executionResult.FirstPathCachedSelections.Count,
                executionResult.CorrelationId);

            cachedReports = await _dataSourceCache.GetCombinationReportsAsync(
                executionResult.EtDate,
                executionResult.TimeSlot,
                executionResult.FirstPathCachedSelections,
                cancellationToken);
        }

        var outcome = _executionStore.MergeReportsAndTryComplete(
            executionResult.CorrelationId,
            cachedReports,
            _timeProvider.GetUtcNow());

        if (outcome.ShouldDispatchDigest && outcome.DigestPayload is not null)
        {
            _logger.LogInformation(
                "[DataBuilder] All {Total} service combination(s) satisfied via Path 1st for CorrelationId {CorrelationId} (Recipient: {RecipientEmail}). Dispatching to EmailFactory.",
                outcome.TotalExpectedCount,
                executionResult.CorrelationId,
                outcome.DigestPayload.RecipientEmail ?? "default");

            await _emailFactoryOrchestrator.SendDigestAsync(outcome.DigestPayload, cancellationToken);
            return;
        }

        _logger.LogInformation(
            "[DataBuilder] Staged {Resolved}/{Total} service combination(s) for CorrelationId {CorrelationId}. Awaiting Path 2nd signal for: [{Pending}].",
            outcome.ResolvedCount,
            outcome.TotalExpectedCount,
            executionResult.CorrelationId,
            string.Join("; ", outcome.RemainingSecondPathServices));
    }

    public async Task NotifySecondPathReadyAsync(
        Guid correlationId,
        IReadOnlyList<ServiceSourceSelection> readySelections,
        CancellationToken cancellationToken = default)
    {
        if (!_executionStore.TryGetScheduleWindow(correlationId, out var etDate, out var timeSlot))
        {
            _logger.LogWarning(
                "[DataBuilder - Path 2nd] Received completion signal for unknown CorrelationId {CorrelationId}.",
                correlationId);
            return;
        }

        var newlyCachedReports = await _dataSourceCache.GetCombinationReportsAsync(
            etDate,
            timeSlot,
            readySelections,
            cancellationToken);

        var outcome = _executionStore.MergeReportsAndTryComplete(
            correlationId,
            newlyCachedReports,
            _timeProvider.GetUtcNow());

        if (!outcome.Found)
        {
            return;
        }

        if (outcome.ShouldDispatchDigest && outcome.DigestPayload is not null)
        {
            _logger.LogInformation(
                "[DataBuilder - Path 2nd] All {Total} service combination(s) resolved (Path 1st: {CacheHits}, Path 2nd: {Enriched}) for CorrelationId {CorrelationId}. Forwarding modular digest to EmailFactory.",
                outcome.TotalExpectedCount,
                outcome.DigestPayload.ExecutiveSummary.FirstPathCacheHits,
                outcome.DigestPayload.ExecutiveSummary.SecondPathEnriched,
                correlationId);

            await _emailFactoryOrchestrator.SendDigestAsync(outcome.DigestPayload, cancellationToken);
            return;
        }

        _logger.LogInformation(
            "[DataBuilder - Path 2nd] Merged {IncomingCount} report(s) ({Resolved}/{Total}) for CorrelationId {CorrelationId}. Still awaiting: [{Pending}].",
            newlyCachedReports.Count,
            outcome.ResolvedCount,
            outcome.TotalExpectedCount,
            correlationId,
            string.Join("; ", outcome.RemainingSecondPathServices));
    }

    public Task FailScheduleAsync(
        Guid correlationId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (_executionStore.MarkFailed(correlationId, reason))
        {
            _logger.LogError(
                "[DataBuilder - Path 2nd] Marked CorrelationId {CorrelationId} as Failed: {Reason}",
                correlationId,
                reason);
        }

        return Task.CompletedTask;
    }
}
