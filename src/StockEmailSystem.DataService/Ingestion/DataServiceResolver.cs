using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.DataRequestSystem;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.DataService.Ingestion;

/// <summary>
/// Stateless V3 DataService resolver coordinating raw_data_cache PG LOCK GATE leases,
/// sync source fetching, durable async webhook initiation (yield-without-blocking),
/// DeepSeek combination synthesis, and graceful degradation.
/// </summary>
public sealed class DataServiceResolver : IDataServiceResolver
{
    private static readonly TimeSpan MaxDailyCombinationTtl = TimeSpan.FromHours(23);
    private static readonly TimeSpan DegradedCombinationTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DefaultSyncRawLease = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan RawFailureCooldown = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SyncPollBudget = TimeSpan.FromSeconds(30);
    private static readonly int[] PollBackoffMilliseconds = [250, 500, 1000, 2000];

    private readonly IDistributedDataCache _distributedCache;
    private readonly IWebhookRunStore _webhookRunStore;
    private readonly IDataRequestRouter _requestRouter;
    private readonly IDeepSeekSummarizerClient _summarizerClient;
    private readonly ApifyOptions _apifyOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DataServiceResolver> _logger;

    public DataServiceResolver(
        IDistributedDataCache distributedCache,
        IWebhookRunStore webhookRunStore,
        IDataRequestRouter requestRouter,
        IDeepSeekSummarizerClient summarizerClient,
        IOptions<ApifyOptions> apifyOptions,
        TimeProvider timeProvider,
        ILogger<DataServiceResolver> logger)
    {
        _distributedCache = distributedCache;
        _webhookRunStore = webhookRunStore;
        _requestRouter = requestRouter;
        _summarizerClient = summarizerClient;
        _apifyOptions = apifyOptions.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<DataServiceResolveResult> ResolveSelectionAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        Guid correlationId,
        string promptHash,
        string ownerWorkerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);

        var availablePayloads = new List<DataSourceRawPayload>();
        var failedSources = new List<string>();
        var pendingWebhookRunIds = new List<string>();

        foreach (var sourceId in selection.CanonicalDataSources)
        {
            cancellationToken.ThrowIfCancellationRequested();

            IDataSourceClient client;
            try
            {
                client = _requestRouter.GetClient(sourceId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[DataService] Unknown data source '{DataSource}' for service {Service}.", sourceId, selection.Service.Value);
                failedSources.Add(sourceId);
                continue;
            }

            if (!client.CanHandleService(selection.Service))
            {
                _logger.LogWarning(
                    "[DataService] Client '{DataSource}' cannot handle service '{Service}'; marking source failed.",
                    client.Metadata.DataSourceId,
                    selection.Service.Value);
                failedSources.Add(client.Metadata.DataSourceId);
                continue;
            }

            var sourceOutcome = await ResolveSingleSourceAsync(
                client,
                selection.Service,
                etDate,
                timeSlot,
                correlationId,
                ownerWorkerId,
                cancellationToken);

            switch (sourceOutcome.Kind)
            {
                case SingleSourceOutcomeKind.Ready when sourceOutcome.Payload is not null:
                    availablePayloads.Add(sourceOutcome.Payload);
                    break;

                case SingleSourceOutcomeKind.AwaitingWebhook when !string.IsNullOrWhiteSpace(sourceOutcome.WebhookRunId):
                    pendingWebhookRunIds.Add(sourceOutcome.WebhookRunId);
                    break;

                default:
                    failedSources.Add(client.Metadata.DataSourceId);
                    break;
            }
        }

        if (pendingWebhookRunIds.Count > 0)
        {
            var distinctRunIds = pendingWebhookRunIds.Distinct(StringComparer.Ordinal).ToList();
            _logger.LogInformation(
                "[DataService] Selection {Service} [{Sources}] yielding to await {RunCount} webhook run(s): [{RunIds}].",
                selection.Service.Value,
                selection.CanonicalSourcesKey,
                distinctRunIds.Count,
                string.Join(", ", distinctRunIds));

            return DataServiceResolveResult.AwaitingWebhooks(distinctRunIds);
        }

        if (availablePayloads.Count == 0)
        {
            _logger.LogWarning(
                "[DataService] All selected sources failed for {Service} [{Sources}] @ {EtDate} {Slot} ET.",
                selection.Service.Value,
                selection.CanonicalSourcesKey,
                etDate,
                timeSlot.Value);

            return DataServiceResolveResult.AllSourcesFailed(failedSources);
        }

        var isDegraded = failedSources.Count > 0;
        var availableSourceIds = availablePayloads
            .Select(p => p.DataSourceId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var availableMetadata = _requestRouter.GetMetadataForSources(availableSourceIds);

        var analysis = await _summarizerClient.SummarizeCombinationAsync(
            selection.Service,
            etDate,
            timeSlot,
            availablePayloads,
            availableMetadata,
            isDegraded ? failedSources : null,
            cancellationToken);

        var recommendedTtl = ComputeRecommendedTtl(availableMetadata, isDegraded);

        var report = new ServiceCombinationReport(
            Service: selection.Service,
            CanonicalDataSources: selection.CanonicalDataSources,
            EtDate: etDate,
            TimeSlot: timeSlot,
            PromptHash: promptHash,
            Analysis: analysis,
            RawPayloads: availablePayloads,
            GeneratedAtUtc: _timeProvider.GetUtcNow());

        return DataServiceResolveResult.Resolved(report, isDegraded, failedSources, recommendedTtl);
    }

    private async Task<SingleSourceOutcome> ResolveSingleSourceAsync(
        IDataSourceClient client,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        Guid correlationId,
        string ownerWorkerId,
        CancellationToken cancellationToken)
    {
        var sourceId = client.Metadata.DataSourceId;

        for (var acquireAttempt = 0; acquireAttempt < 3; acquireAttempt++)
        {
            var gate = await _distributedCache.TryAcquireRawGateAsync(
                sourceId,
                service,
                etDate,
                timeSlot,
                ownerWorkerId,
                DefaultSyncRawLease,
                maxAttempts: 3,
                cancellationToken: cancellationToken);

            switch (gate.Kind)
            {
                case CacheLeaseOutcomeKind.Hit when gate.Value is not null:
                    return SingleSourceOutcome.Ready(gate.Value);

                case CacheLeaseOutcomeKind.FailedCooldown:
                    _logger.LogWarning(
                        "[DataService] Raw cache in FAILED cooldown for {DataSource}/{Service}: {Error}",
                        sourceId,
                        service.Value,
                        gate.ErrorMessage ?? "recent failure");
                    return SingleSourceOutcome.Failed();

                case CacheLeaseOutcomeKind.Acquired:
                    return await FetchOwnedSourceAsync(
                        client,
                        service,
                        etDate,
                        timeSlot,
                        correlationId,
                        ownerWorkerId,
                        cancellationToken);

                case CacheLeaseOutcomeKind.PendingByOther:
                    if (client.Metadata.UsesWebhook)
                    {
                        var webhookWait = await WaitForActiveWebhookRunRegistrationAsync(
                            sourceId,
                            service,
                            etDate,
                            timeSlot,
                            cancellationToken);

                        if (webhookWait.ShouldReacquire)
                        {
                            continue;
                        }

                        return webhookWait.Outcome;
                    }

                    var syncPoll = await PollSyncRawCacheAsync(
                        sourceId,
                        service,
                        etDate,
                        timeSlot,
                        cancellationToken);

                    if (syncPoll.ShouldReacquire)
                    {
                        continue;
                    }

                    return syncPoll.Outcome;

                default:
                    // Missing -> retry acquire once
                    continue;
            }
        }

        return SingleSourceOutcome.Failed();
    }

    private async Task<SingleSourceOutcome> FetchOwnedSourceAsync(
        IDataSourceClient client,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        Guid correlationId,
        string ownerWorkerId,
        CancellationToken cancellationToken)
    {
        var sourceId = client.Metadata.DataSourceId;

        try
        {
            var batch = await client.FetchAsync(
                new DataSourceFetchRequest(correlationId, etDate, timeSlot, [service]),
                cancellationToken);

            if (batch.IsAwaitingWebhook && !string.IsNullOrWhiteSpace(batch.PendingWebhookRunId))
            {
                var webhookTimeout = TimeSpan.FromSeconds(Math.Max(30, _apifyOptions.WebhookTimeoutSeconds));
                await _distributedCache.ExtendRawLeaseAsync(
                    sourceId,
                    service,
                    etDate,
                    timeSlot,
                    ownerWorkerId,
                    webhookTimeout,
                    cancellationToken);

                var nowUtc = _timeProvider.GetUtcNow();
                await _webhookRunStore.RegisterRunAsync(
                    new InFlightWebhookRun
                    {
                        RunId = batch.PendingWebhookRunId,
                        DataSourceId = sourceId,
                        EtDate = etDate,
                        TimeSlot = timeSlot.Value,
                        DefaultDatasetId = batch.PendingDefaultDatasetId,
                        ServicesJson = JsonSerializer.Serialize(new[] { service.Value }),
                        Status = WebhookRunStatus.AwaitingWebhook,
                        TimeoutAtUtc = nowUtc.Add(webhookTimeout),
                        CreatedAtUtc = nowUtc,
                        UpdatedAtUtc = nowUtc
                    },
                    cancellationToken);

                return SingleSourceOutcome.AwaitingWebhook(batch.PendingWebhookRunId);
            }

            if (batch.CompletedPayloads.TryGetValue(service, out var payload))
            {
                await _distributedCache.MarkRawReadyAsync(
                    payload,
                    client.Metadata.CacheTtl,
                    ownerWorkerId,
                    cancellationToken);

                return SingleSourceOutcome.Ready(payload);
            }

            await _distributedCache.MarkRawFailedAsync(
                sourceId,
                service,
                etDate,
                timeSlot,
                $"Data source '{sourceId}' returned no payload for '{service.Value}'.",
                RawFailureCooldown,
                ownerWorkerId: ownerWorkerId,
                cancellationToken: cancellationToken);

            return SingleSourceOutcome.Failed();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "[DataService] Fetch failed for {DataSource}/{Service} @ {EtDate} {Slot} ET.",
                sourceId,
                service.Value,
                etDate,
                timeSlot.Value);

            await _distributedCache.MarkRawFailedAsync(
                sourceId,
                service,
                etDate,
                timeSlot,
                ex.Message,
                RawFailureCooldown,
                ownerWorkerId: ownerWorkerId,
                cancellationToken: CancellationToken.None);

            return SingleSourceOutcome.Failed();
        }
    }

    private async Task<(SingleSourceOutcome Outcome, bool ShouldReacquire)> WaitForActiveWebhookRunRegistrationAsync(
        string sourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var activeRun = await _webhookRunStore.FindActiveRunForServiceAsync(
                sourceId,
                service,
                etDate,
                timeSlot,
                cancellationToken);

            if (activeRun is not null)
            {
                return (SingleSourceOutcome.AwaitingWebhook(activeRun.RunId), false);
            }

            var state = await _distributedCache.GetRawGateStateAsync(
                sourceId,
                service,
                etDate,
                timeSlot,
                cancellationToken);

            if (state.Kind == CacheLeaseOutcomeKind.Hit && state.Value is not null)
            {
                return (SingleSourceOutcome.Ready(state.Value), false);
            }

            if (state.Kind == CacheLeaseOutcomeKind.FailedCooldown)
            {
                return (SingleSourceOutcome.Failed(), false);
            }

            if (state.Kind == CacheLeaseOutcomeKind.Missing ||
                (state.LockedUntilUtc.HasValue && state.LockedUntilUtc.Value <= _timeProvider.GetUtcNow()))
            {
                return (SingleSourceOutcome.Failed(), true);
            }

            if (attempt < 4)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), _timeProvider, cancellationToken);
            }
        }

        return (SingleSourceOutcome.Failed(), false);
    }

    private async Task<(SingleSourceOutcome Outcome, bool ShouldReacquire)> PollSyncRawCacheAsync(
        string sourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken)
    {
        var deadlineUtc = _timeProvider.GetUtcNow().Add(SyncPollBudget);
        var pollIndex = 0;

        while (_timeProvider.GetUtcNow() < deadlineUtc)
        {
            var baseMs = PollBackoffMilliseconds[Math.Min(pollIndex, PollBackoffMilliseconds.Length - 1)];
            var jitterMs = Random.Shared.Next(0, Math.Max(25, baseMs / 4));
            var delay = TimeSpan.FromMilliseconds(baseMs + jitterMs);
            pollIndex++;

            await Task.Delay(delay, _timeProvider, cancellationToken);

            var state = await _distributedCache.GetRawGateStateAsync(
                sourceId,
                service,
                etDate,
                timeSlot,
                cancellationToken);

            switch (state.Kind)
            {
                case CacheLeaseOutcomeKind.Hit when state.Value is not null:
                    return (SingleSourceOutcome.Ready(state.Value), false);

                case CacheLeaseOutcomeKind.FailedCooldown:
                    return (SingleSourceOutcome.Failed(), false);

                case CacheLeaseOutcomeKind.Missing:
                    return (SingleSourceOutcome.Failed(), true);

                case CacheLeaseOutcomeKind.PendingByOther
                    when state.LockedUntilUtc.HasValue && state.LockedUntilUtc.Value <= _timeProvider.GetUtcNow():
                    return (SingleSourceOutcome.Failed(), true);
            }
        }

        _logger.LogWarning(
            "[DataService] Timed out polling pending raw_data_cache entry for {DataSource}/{Service}.",
            sourceId,
            service.Value);
        return (SingleSourceOutcome.Failed(), false);
    }

    private static TimeSpan ComputeRecommendedTtl(
        IReadOnlyList<DataSourceMetadata> metadata,
        bool isDegraded)
    {
        if (isDegraded)
        {
            return DegradedCombinationTtl;
        }

        var minSourceTtl = metadata.Count > 0
            ? metadata.Min(m => m.CacheTtl)
            : TimeSpan.FromHours(1);

        return minSourceTtl < MaxDailyCombinationTtl ? minSourceTtl : MaxDailyCombinationTtl;
    }

    private enum SingleSourceOutcomeKind
    {
        Ready,
        AwaitingWebhook,
        Failed
    }

    private sealed record SingleSourceOutcome(
        SingleSourceOutcomeKind Kind,
        DataSourceRawPayload? Payload = null,
        string? WebhookRunId = null)
    {
        public static SingleSourceOutcome Ready(DataSourceRawPayload payload) =>
            new(SingleSourceOutcomeKind.Ready, Payload: payload);

        public static SingleSourceOutcome AwaitingWebhook(string runId) =>
            new(SingleSourceOutcomeKind.AwaitingWebhook, WebhookRunId: runId);

        public static SingleSourceOutcome Failed() =>
            new(SingleSourceOutcomeKind.Failed);
    }
}
