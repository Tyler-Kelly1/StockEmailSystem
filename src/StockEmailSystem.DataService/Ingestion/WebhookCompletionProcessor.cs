using System.Text.Json;
using Microsoft.Extensions.Logging;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.DataRequestSystem;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.DataService.Ingestion;

/// <summary>
/// Durable Control-Plane webhook completion processor.
/// Idempotently fetches Apify datasets, marks raw_data_cache READY or FAILED in PostgreSQL,
/// transitions in_flight_webhook_runs, and re-enqueues only waiting jobs whose pending runs are ALL terminal.
/// </summary>
public sealed class WebhookCompletionProcessor : IApifyWebhookHandler
{
    private static readonly TimeSpan RawFailureCooldown = TimeSpan.FromSeconds(30);

    private readonly IWebhookRunStore _webhookRunStore;
    private readonly IDistributedDataCache _distributedCache;
    private readonly IApifyClient _apifyClient;
    private readonly IDataRequestRouter _requestRouter;
    private readonly IJobEnqueuer _jobEnqueuer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WebhookCompletionProcessor> _logger;

    public WebhookCompletionProcessor(
        IWebhookRunStore webhookRunStore,
        IDistributedDataCache distributedCache,
        IApifyClient apifyClient,
        IDataRequestRouter requestRouter,
        IJobEnqueuer jobEnqueuer,
        TimeProvider timeProvider,
        ILogger<WebhookCompletionProcessor> logger)
    {
        _webhookRunStore = webhookRunStore;
        _distributedCache = distributedCache;
        _apifyClient = apifyClient;
        _requestRouter = requestRouter;
        _jobEnqueuer = jobEnqueuer;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<WebhookProcessingResult> HandleWebhookAsync(
        ApifyWebhookPayload payload,
        Guid? queryCorrelationId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var runId = payload.ResolvedRunId;
        var correlationId = queryCorrelationId ?? payload.CorrelationId;
        var status = payload.ResolvedStatus;

        if (string.IsNullOrWhiteSpace(runId))
        {
            return new WebhookProcessingResult(
                Matched: false,
                RunId: null,
                CorrelationId: correlationId,
                Status: status,
                CorrelatedServiceCount: 0);
        }

        var run = await _webhookRunStore.GetByRunIdAsync(runId, cancellationToken);
        if (run is null)
        {
            return new WebhookProcessingResult(
                Matched: false,
                RunId: runId,
                CorrelationId: correlationId,
                Status: status,
                CorrelatedServiceCount: 0);
        }

        if (run.Status != WebhookRunStatus.AwaitingWebhook)
        {
            _logger.LogInformation(
                "[WebhookCompletion] Ignoring duplicate callback for already-terminal RunId {RunId} (CurrentStatus={Status}).",
                run.RunId,
                run.Status);

            return new WebhookProcessingResult(
                Matched: true,
                RunId: run.RunId,
                CorrelationId: correlationId,
                Status: "ALREADY_PROCESSED",
                CorrelatedServiceCount: 0);
        }

        var services = ParseServiceNames(run.ServicesJson);
        var slotResult = TriggerTimeSlot.Create(run.TimeSlot);
        if (slotResult.IsFailure)
        {
            throw new InvalidOperationException($"Invalid stored TimeSlot '{run.TimeSlot}' on webhook run '{run.RunId}'.");
        }

        var slot = slotResult.Value;
        bool transitioned;

        if (string.Equals(status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
        {
            var datasetId = !string.IsNullOrWhiteSpace(payload.ResolvedDatasetId)
                ? payload.ResolvedDatasetId!
                : run.DefaultDatasetId;

            if (string.IsNullOrWhiteSpace(datasetId))
            {
                await MarkAllServicesFailedAsync(run, services, slot, "Apify webhook succeeded without a dataset ID.", cancellationToken);
                transitioned = await _webhookRunStore.MarkRunFailedAsync(run.RunId, "Missing dataset ID.", cancellationToken);
            }
            else
            {
                try
                {
                    var sentimentByTicker = await _apifyClient.GetDatasetItemsAsync(datasetId, cancellationToken);
                    var apifyClient = _requestRouter.GetClient(run.DataSourceId);
                    var fetchedAt = _timeProvider.GetUtcNow();

                    foreach (var service in services)
                    {
                        if (service.TryExtractTicker(out var ticker) &&
                            sentimentByTicker.TryGetValue(ticker, out var sentiment))
                        {
                            var rawJson = JsonSerializer.Serialize(new
                            {
                                dataSource = DataSourceIds.ApifySentiment,
                                service = service.Value,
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

                            var rawPayload = new DataSourceRawPayload(
                                DataSourceId: run.DataSourceId,
                                Service: service,
                                EtDate: run.EtDate,
                                TimeSlot: slot,
                                RawJson: rawJson,
                                FetchedAtUtc: fetchedAt,
                                Sentiment: sentiment);

                            await _distributedCache.MarkRawReadyAsync(
                                rawPayload,
                                apifyClient.Metadata.CacheTtl,
                                ownerWorkerId: null,
                                cancellationToken: cancellationToken);
                        }
                        else
                        {
                            await _distributedCache.MarkRawFailedAsync(
                                run.DataSourceId,
                                service,
                                run.EtDate,
                                slot,
                                $"Apify dataset '{datasetId}' contained no sentiment data for {service.Value}.",
                                RawFailureCooldown,
                                cancellationToken: cancellationToken);
                        }
                    }

                    transitioned = await _webhookRunStore.MarkRunCompletedAsync(run.RunId, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "[WebhookCompletion] Failed fetching Apify dataset {DatasetId} for RunId {RunId}; marking failed so waiting jobs can degrade gracefully.",
                        datasetId,
                        run.RunId);

                    await MarkAllServicesFailedAsync(run, services, slot, ex.Message, CancellationToken.None);
                    transitioned = await _webhookRunStore.MarkRunFailedAsync(run.RunId, ex.Message, CancellationToken.None);
                }
            }
        }
        else
        {
            var reason = $"Apify run '{run.RunId}' ended with non-success status '{status}'.";
            await MarkAllServicesFailedAsync(run, services, slot, reason, cancellationToken);
            transitioned = string.Equals(status, "TIMED-OUT", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(status, "TIMED_OUT", StringComparison.OrdinalIgnoreCase)
                ? await _webhookRunStore.MarkRunTimedOutAsync(run.RunId, reason, cancellationToken)
                : await _webhookRunStore.MarkRunFailedAsync(run.RunId, reason, cancellationToken);
        }

        if (transitioned)
        {
            var readyJobs = await _webhookRunStore.GetReadyJobsToResumeForRunAsync(run.RunId, cancellationToken);
            foreach (var jobToResume in readyJobs)
            {
                _jobEnqueuer.EnqueueUserJob(
                    jobToResume.JobId,
                    jobToResume.EtDate,
                    jobToResume.TimeSlot,
                    jobToResume.CorrelationId,
                    jobToResume.ReleaseImmediately);
            }

            _logger.LogInformation(
                "[WebhookCompletion] RunId {RunId} transitioned ({Status}); re-enqueued {ReadyJobCount} unblocked job(s).",
                run.RunId,
                status,
                readyJobs.Count);
        }

        return new WebhookProcessingResult(
            Matched: true,
            RunId: run.RunId,
            CorrelationId: correlationId,
            Status: status,
            CorrelatedServiceCount: services.Count);
    }

    private async Task MarkAllServicesFailedAsync(
        InFlightWebhookRun run,
        IReadOnlyList<ServiceName> services,
        TriggerTimeSlot slot,
        string reason,
        CancellationToken cancellationToken)
    {
        foreach (var service in services)
        {
            await _distributedCache.MarkRawFailedAsync(
                run.DataSourceId,
                service,
                run.EtDate,
                slot,
                reason,
                RawFailureCooldown,
                cancellationToken: cancellationToken);
        }
    }

    public static IReadOnlyList<ServiceName> ParseServiceNames(string? servicesJson)
    {
        if (string.IsNullOrWhiteSpace(servicesJson))
        {
            return [];
        }

        try
        {
            var raw = JsonSerializer.Deserialize<List<string>>(servicesJson) ?? [];
            var result = new List<ServiceName>();
            foreach (var item in raw)
            {
                var parsed = ServiceName.Create(item);
                if (parsed.IsSuccess)
                {
                    result.Add(parsed.Value);
                }
            }

            return result;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
