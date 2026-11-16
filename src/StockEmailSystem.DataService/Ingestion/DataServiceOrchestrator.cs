using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.DataRequestSystem;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.DataService.Ingestion;

/// <summary>
/// Consolidated V2 DataService Orchestrator (DataRequestSystem + NLPService + IDataSourceCache).
/// Routes each selection only to its enabled legal IDataSourceClients, reuses cached raw payloads,
/// runs full-context LLM synthesis with selected source prompts, writes both raw & combination reports
/// to IDataSourceCache, and keeps the completion signal to DataBuilder alive.
/// </summary>
public sealed class DataServiceOrchestrator : IDataServiceOrchestrator, IApifyWebhookHandler
{
    private static readonly TimeSpan MaxDailyCombinationTtl = TimeSpan.FromHours(23);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> CombinationLocks = new(StringComparer.OrdinalIgnoreCase);

    private readonly IDataRequestRouter _requestRouter;
    private readonly IApifyClient _apifyClient;
    private readonly IApifyInFlightRunStore _inFlightRunStore;
    private readonly IDeepSeekSummarizerClient _summarizerClient;
    private readonly IDataSourceCache _dataSourceCache;
    private readonly IPromptVersionProvider _promptVersionProvider;
    private readonly IDataBuilderOrchestrator? _dataBuilderOrchestrator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DataServiceOrchestrator> _logger;

    public DataServiceOrchestrator(
        IDataRequestRouter requestRouter,
        IApifyClient apifyClient,
        IApifyInFlightRunStore inFlightRunStore,
        IDeepSeekSummarizerClient summarizerClient,
        IDataSourceCache dataSourceCache,
        IPromptVersionProvider promptVersionProvider,
        TimeProvider timeProvider,
        ILogger<DataServiceOrchestrator> logger,
        IDataBuilderOrchestrator? dataBuilderOrchestrator = null)
    {
        _requestRouter = requestRouter;
        _apifyClient = apifyClient;
        _inFlightRunStore = inFlightRunStore;
        _summarizerClient = summarizerClient;
        _dataSourceCache = dataSourceCache;
        _promptVersionProvider = promptVersionProvider;
        _timeProvider = timeProvider;
        _logger = logger;
        _dataBuilderOrchestrator = dataBuilderOrchestrator;
    }

    public async Task EnqueueMissingRequestsAsync(
        Guid correlationId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> missingSelections,
        CancellationToken cancellationToken = default)
    {
        if (missingSelections.Count == 0)
        {
            return;
        }

        _logger.LogInformation(
            "[DataService - Path 2nd] Processing {Count} missing selection(s) for CorrelationId {CorrelationId} @ {EtDate} {Slot} ET.",
            missingSelections.Count,
            correlationId,
            etDate.ToString("yyyy-MM-dd"),
            timeSlot.Value);

        // Group required services per requested DataSourceId
        var servicesBySource = new Dictionary<string, HashSet<ServiceName>>(StringComparer.OrdinalIgnoreCase);
        foreach (var selection in missingSelections)
        {
            foreach (var sourceId in selection.CanonicalDataSources)
            {
                if (!servicesBySource.TryGetValue(sourceId, out var set))
                {
                    set = new HashSet<ServiceName>();
                    servicesBySource[sourceId] = set;
                }

                set.Add(selection.Service);
            }
        }

        // Check raw cache per DataSourceId so overlapping combinations reuse cached raw data
        var cachedRawBySource = new Dictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>(StringComparer.OrdinalIgnoreCase);
        var missingBySource = new Dictionary<string, IReadOnlyList<ServiceName>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (sourceId, serviceSet) in servicesBySource)
        {
            var requestedServices = serviceSet.OrderBy(s => s.Value, StringComparer.OrdinalIgnoreCase).ToList();
            var cached = await _dataSourceCache.GetRawPayloadsAsync(etDate, timeSlot, sourceId, requestedServices, cancellationToken);
            cachedRawBySource[sourceId] = cached;

            var missingForSource = requestedServices.Where(s => !cached.ContainsKey(s)).ToList();
            if (missingForSource.Count > 0)
            {
                missingBySource[sourceId] = missingForSource;
            }
        }

        var syncSources = new List<(IDataSourceClient Client, IReadOnlyList<ServiceName> Services)>();
        var webhookSources = new List<(IDataSourceClient Client, IReadOnlyList<ServiceName> Services)>();

        foreach (var (sourceId, services) in missingBySource)
        {
            var client = _requestRouter.GetClient(sourceId);
            foreach (var service in services)
            {
                if (!client.CanHandleService(service))
                {
                    throw new InvalidOperationException(
                        $"DataSourceClient '{client.Metadata.DataSourceId}' cannot handle service '{service.Value}'.");
                }
            }

            if (client.Metadata.UsesWebhook)
            {
                webhookSources.Add((client, services));
            }
            else
            {
                syncSources.Add((client, services));
            }
        }

        // If no webhook source is missing, run sync sources + summarize + write cache + signal DataBuilder immediately
        if (webhookSources.Count == 0)
        {
            var fetchedSyncBySource = await FetchSyncSourcesAsync(
                correlationId,
                etDate,
                timeSlot,
                syncSources,
                cancellationToken);

            await SummarizeCacheAndSignalAsync(
                correlationId,
                etDate,
                timeSlot,
                missingSelections,
                cachedRawBySource,
                fetchedSyncBySource,
                cancellationToken);
            return;
        }

        // Start sync sources in background (using CancellationToken.None so they outlive trigger request)
        // and initiate async webhook run(s)
        var syncFetchTask = FetchSyncSourcesAsync(
            correlationId,
            etDate,
            timeSlot,
            syncSources,
            CancellationToken.None);

        foreach (var (webhookClient, webhookServices) in webhookSources)
        {
            var batchResult = await webhookClient.FetchAsync(
                new DataSourceFetchRequest(correlationId, etDate, timeSlot, webhookServices),
                cancellationToken);

            if (!batchResult.IsAwaitingWebhook || string.IsNullOrWhiteSpace(batchResult.PendingWebhookRunId))
            {
                throw new InvalidOperationException(
                    $"Webhook client '{webhookClient.Metadata.DataSourceId}' did not return a PendingWebhookRunId.");
            }

            _inFlightRunStore.RegisterPendingRun(
                runId: batchResult.PendingWebhookRunId,
                correlationId: correlationId,
                defaultDatasetId: batchResult.PendingDefaultDatasetId ?? string.Empty,
                etDate: etDate,
                timeSlot: timeSlot,
                pendingSelections: missingSelections,
                cachedRawBySource: cachedRawBySource,
                syncFetchTask: syncFetchTask);
        }
    }

    public async Task<WebhookProcessingResult> HandleWebhookAsync(
        ApifyWebhookPayload payload,
        Guid? queryCorrelationId = null,
        CancellationToken cancellationToken = default)
    {
        if (!_inFlightRunStore.TryTakePendingRun(payload, queryCorrelationId, out var pendingRun) || pendingRun is null)
        {
            return new WebhookProcessingResult(
                Matched: false,
                RunId: payload.ResolvedRunId,
                CorrelationId: queryCorrelationId ?? payload.CorrelationId,
                Status: payload.ResolvedStatus,
                CorrelatedServiceCount: 0);
        }

        try
        {
            var status = payload.ResolvedStatus;
            if (!string.Equals(status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Apify run '{pendingRun.RunId}' for CorrelationId '{pendingRun.CorrelationId}' completed with non-success status '{status}'.");
            }

            var datasetId = !string.IsNullOrWhiteSpace(payload.ResolvedDatasetId)
                ? payload.ResolvedDatasetId!
                : pendingRun.DefaultDatasetId;

            var sentimentByTicker = await _apifyClient.GetDatasetItemsAsync(datasetId, cancellationToken);
            var apifyClient = _requestRouter.GetClient(DataSourceIds.ApifySentiment);
            var fetchedAt = _timeProvider.GetUtcNow();

            var apifyPayloads = new Dictionary<ServiceName, DataSourceRawPayload>();
            foreach (var selection in pendingRun.PendingSelections)
            {
                if (!selection.CanonicalDataSources.Contains(DataSourceIds.ApifySentiment, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!selection.Service.TryExtractTicker(out var ticker) ||
                    !sentimentByTicker.TryGetValue(ticker, out var sentiment))
                {
                    continue;
                }

                var rawJson = JsonSerializer.Serialize(new
                {
                    dataSource = DataSourceIds.ApifySentiment,
                    service = selection.Service.Value,
                    ticker = sentiment.Ticker.Value,
                    name = sentiment.Name,
                    rank = sentiment.Rank,
                    rank_24h_ago = sentiment.Rank24hAgo,
                    rank_change = sentiment.RankChange,
                    mentions_24h = sentiment.Mentions24h,
                    mentions_24h_ago = sentiment.Mentions24hAgo,
                    mention_change_pct = sentiment.MentionChangePercent,
                    upvotes_24h = sentiment.Upvotes24h,
                    engagement_ratio = sentiment.EngagementRatio,
                    sentiment_signal = sentiment.SentimentSignal,
                    source = sentiment.Source,
                    scraped_at = sentiment.ScrapedAtUtc
                });

                apifyPayloads[selection.Service] = new DataSourceRawPayload(
                    DataSourceId: DataSourceIds.ApifySentiment,
                    Service: selection.Service,
                    EtDate: pendingRun.EtDate,
                    TimeSlot: pendingRun.TimeSlot,
                    RawJson: rawJson,
                    FetchedAtUtc: fetchedAt,
                    Sentiment: sentiment);
            }

            if (apifyPayloads.Count > 0)
            {
                await _dataSourceCache.SetRawPayloadsAsync(
                    apifyPayloads.Values.ToList(),
                    apifyClient.Metadata.CacheTtl,
                    cancellationToken);
            }

            IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> syncFetchedBySource;
            try
            {
                syncFetchedBySource = await pendingRun.SyncFetchTask;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(
                    ex,
                    "[DataService - Path 2nd] Sync source retrieval failed for CorrelationId {CorrelationId}; continuing with available payloads.",
                    pendingRun.CorrelationId);
                syncFetchedBySource = new Dictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>(StringComparer.OrdinalIgnoreCase);
            }

            var combinedFetched = new Dictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>(syncFetchedBySource, StringComparer.OrdinalIgnoreCase)
            {
                [DataSourceIds.ApifySentiment] = apifyPayloads
            };

            await SummarizeCacheAndSignalAsync(
                pendingRun.CorrelationId,
                pendingRun.EtDate,
                pendingRun.TimeSlot,
                pendingRun.PendingSelections,
                pendingRun.CachedRawBySource,
                combinedFetched,
                cancellationToken);

            return new WebhookProcessingResult(
                Matched: true,
                RunId: pendingRun.RunId,
                CorrelationId: pendingRun.CorrelationId,
                Status: status,
                CorrelatedServiceCount: pendingRun.PendingSelections.Count);
        }
        catch (Exception ex)
        {
            if (_dataBuilderOrchestrator is not null)
            {
                await _dataBuilderOrchestrator.FailScheduleAsync(
                    pendingRun.CorrelationId,
                    ex.Message,
                    CancellationToken.None);
            }

            throw;
        }
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>> FetchSyncSourcesAsync(
        Guid correlationId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<(IDataSourceClient Client, IReadOnlyList<ServiceName> Services)> syncSources,
        CancellationToken cancellationToken)
    {
        var results = new Dictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (client, services) in syncSources)
        {
            try
            {
                var batch = await client.FetchAsync(
                    new DataSourceFetchRequest(correlationId, etDate, timeSlot, services),
                    cancellationToken);

                if (batch.CompletedPayloads.Count > 0)
                {
                    await _dataSourceCache.SetRawPayloadsAsync(
                        batch.CompletedPayloads.Values.ToList(),
                        client.Metadata.CacheTtl,
                        cancellationToken);
                }

                results[client.Metadata.DataSourceId] = batch.CompletedPayloads;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(
                    ex,
                    "[DataService - Path 2nd] Failed fetching from {DataSource} for CorrelationId {CorrelationId}; continuing with remaining sources.",
                    client.Metadata.DataSourceId,
                    correlationId);
                results[client.Metadata.DataSourceId] = new Dictionary<ServiceName, DataSourceRawPayload>();
            }
        }

        return results;
    }

    private async Task SummarizeCacheAndSignalAsync(
        Guid correlationId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> targetSelections,
        IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> cachedRawBySource,
        IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> fetchedRawBySource,
        CancellationToken cancellationToken)
    {
        var allRawBySource = MergeRawDictionaries(cachedRawBySource, fetchedRawBySource);

        foreach (var selection in targetSelections)
        {
            var promptHash = _promptVersionProvider.ComputeCombinationPromptHash(selection.CanonicalDataSources);
            var lockKey = $"{selection.Service.Value}:[{selection.CanonicalSourcesKey}]:{etDate:yyyy-MM-dd}T{timeSlot.Value}:{promptHash}";
            var gate = CombinationLocks.GetOrAdd(lockKey, static _ => new SemaphoreSlim(1, 1));

            await gate.WaitAsync(cancellationToken);
            try
            {
                // Single-flight check: another concurrent job may have already populated the combination report
                var existing = await _dataSourceCache.GetCombinationReportsAsync(etDate, timeSlot, [selection], cancellationToken);
                if (existing.Count > 0)
                {
                    continue;
                }

                var rawPayloadsForSelection = new List<DataSourceRawPayload>();
                foreach (var sourceId in selection.CanonicalDataSources)
                {
                    if (allRawBySource.TryGetValue(sourceId, out var byService) &&
                        byService.TryGetValue(selection.Service, out var payload))
                    {
                        rawPayloadsForSelection.Add(payload);
                    }
                }

                var selectedMetadata = _requestRouter.GetMetadataForSources(selection.CanonicalDataSources);
                var analysis = await _summarizerClient.SummarizeCombinationAsync(
                    selection.Service,
                    etDate,
                    timeSlot,
                    rawPayloadsForSelection,
                    selectedMetadata,
                    cancellationToken);

                var minSourceTtl = selectedMetadata.Count > 0
                    ? selectedMetadata.Min(m => m.CacheTtl)
                    : TimeSpan.FromHours(1);
                var reportTtl = minSourceTtl < MaxDailyCombinationTtl ? minSourceTtl : MaxDailyCombinationTtl;

                var report = new ServiceCombinationReport(
                    Service: selection.Service,
                    CanonicalDataSources: selection.CanonicalDataSources,
                    EtDate: etDate,
                    TimeSlot: timeSlot,
                    PromptHash: promptHash,
                    Analysis: analysis,
                    RawPayloads: rawPayloadsForSelection,
                    GeneratedAtUtc: _timeProvider.GetUtcNow());

                await _dataSourceCache.SetCombinationReportAsync(report, reportTtl, cancellationToken);
            }
            finally
            {
                gate.Release();
            }
        }

        // Keep the completion signal to DataBuilder alive so DataBuilder reads finished reports from IDataSourceCache
        if (_dataBuilderOrchestrator is not null)
        {
            await _dataBuilderOrchestrator.NotifySecondPathReadyAsync(
                correlationId,
                targetSelections,
                cancellationToken);
        }
    }

    private static Dictionary<string, Dictionary<ServiceName, DataSourceRawPayload>> MergeRawDictionaries(
        IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> first,
        IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> second)
    {
        var merged = new Dictionary<string, Dictionary<ServiceName, DataSourceRawPayload>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (sourceId, map) in first)
        {
            merged[sourceId] = new Dictionary<ServiceName, DataSourceRawPayload>(map);
        }

        foreach (var (sourceId, map) in second)
        {
            if (!merged.TryGetValue(sourceId, out var target))
            {
                target = new Dictionary<ServiceName, DataSourceRawPayload>();
                merged[sourceId] = target;
            }

            foreach (var (service, payload) in map)
            {
                target[service] = payload;
            }
        }

        return merged;
    }
}
