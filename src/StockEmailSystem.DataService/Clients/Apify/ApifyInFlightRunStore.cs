using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.DataService.Clients.Apify;

/// <summary>
/// Thread-safe in-memory store holding pending Path 2nd runs until the Apify webhook completes.
/// </summary>
public sealed class ApifyInFlightRunStore : IApifyInFlightRunStore
{
    private readonly ConcurrentDictionary<string, InFlightIngestionRun> _pendingByRunId = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Guid, string> _runIdByCorrelationId = new();
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ApifyInFlightRunStore> _logger;

    public ApifyInFlightRunStore(TimeProvider timeProvider, ILogger<ApifyInFlightRunStore> logger)
    {
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public void RegisterPendingRun(
        string runId,
        Guid correlationId,
        string defaultDatasetId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> pendingSelections,
        IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> cachedRawBySource,
        Task<IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>> syncFetchTask)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultDatasetId);

        var entry = new InFlightIngestionRun(
            RunId: runId,
            CorrelationId: correlationId,
            DefaultDatasetId: defaultDatasetId,
            EtDate: etDate,
            TimeSlot: timeSlot,
            PendingSelections: pendingSelections,
            CachedRawBySource: cachedRawBySource,
            SyncFetchTask: syncFetchTask,
            RegisteredAtUtc: _timeProvider.GetUtcNow());

        _pendingByRunId[runId] = entry;
        _runIdByCorrelationId[correlationId] = runId;

        _logger.LogInformation(
            "Registered in-flight Apify run {RunId} (DatasetId: {DatasetId}, CorrelationId: {CorrelationId}, Slot: {EtDate} {Slot} ET) awaiting webhook.",
            runId,
            defaultDatasetId,
            correlationId,
            etDate.ToString("yyyy-MM-dd"),
            timeSlot.Value);
    }

    public bool TryTakePendingRun(
        ApifyWebhookPayload payload,
        Guid? queryCorrelationId,
        out InFlightIngestionRun? pendingRun)
    {
        var effectiveCorrelationId = queryCorrelationId ?? payload.CorrelationId;
        var resolvedRunId = payload.ResolvedRunId;

        InFlightIngestionRun? found = null;

        if (!string.IsNullOrWhiteSpace(resolvedRunId))
        {
            _pendingByRunId.TryRemove(resolvedRunId, out found);
        }

        if (found is null && effectiveCorrelationId.HasValue &&
            _runIdByCorrelationId.TryRemove(effectiveCorrelationId.Value, out var mappedRunId))
        {
            _pendingByRunId.TryRemove(mappedRunId, out found);
        }

        if (found is not null)
        {
            _runIdByCorrelationId.TryRemove(found.CorrelationId, out _);
            pendingRun = found;
            return true;
        }

        _logger.LogWarning(
            "Received Apify webhook (RunId: {RunId}, CorrelationId: {CorrelationId}), but no matching pending run was found.",
            resolvedRunId,
            effectiveCorrelationId);

        pendingRun = null;
        return false;
    }

    public IReadOnlyList<PendingApifyRunInfo> GetPendingRuns() =>
        _pendingByRunId.Values
            .OrderBy(e => e.RegisteredAtUtc)
            .Select(e => new PendingApifyRunInfo(
                e.RunId,
                e.CorrelationId,
                e.DefaultDatasetId,
                e.PendingSelections.Select(s => s.Service.Value).ToList(),
                e.RegisteredAtUtc))
            .ToList();
}
