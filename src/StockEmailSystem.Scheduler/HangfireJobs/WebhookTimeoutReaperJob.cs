using System.ComponentModel;
using Hangfire;
using Microsoft.Extensions.Logging;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Scheduler.HangfireJobs;

/// <summary>
/// Recurring Hangfire job (every 1 minute UTC) that inspects overdue in_flight_webhook_runs.
/// Performs a rescue status check against Apify before timing out and resuming waiting jobs for graceful degradation.
/// </summary>
public interface IWebhookTimeoutReaperJob
{
    [Queue(JobQueueNames.ControlPlane)]
    [DisplayName("Webhook Timeout Reaper — Rescue or Timeout Overdue Runs")]
    Task<int> ExecuteAsync(CancellationToken cancellationToken = default);
}

public sealed class WebhookTimeoutReaperJob : IWebhookTimeoutReaperJob
{
    public const string RecurringJobId = "webhook-timeout-reaper";

    private static readonly TimeSpan RawFailureCooldown = TimeSpan.FromSeconds(30);

    private readonly IWebhookRunStore _webhookRunStore;
    private readonly IDistributedDataCache _distributedCache;
    private readonly IApifyClient _apifyClient;
    private readonly IApifyWebhookHandler _webhookHandler;
    private readonly IJobEnqueuer _jobEnqueuer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WebhookTimeoutReaperJob> _logger;

    public WebhookTimeoutReaperJob(
        IWebhookRunStore webhookRunStore,
        IDistributedDataCache distributedCache,
        IApifyClient apifyClient,
        IApifyWebhookHandler webhookHandler,
        IJobEnqueuer jobEnqueuer,
        TimeProvider timeProvider,
        ILogger<WebhookTimeoutReaperJob> logger)
    {
        _webhookRunStore = webhookRunStore;
        _distributedCache = distributedCache;
        _apifyClient = apifyClient;
        _webhookHandler = webhookHandler;
        _jobEnqueuer = jobEnqueuer;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    [Queue(JobQueueNames.ControlPlane)]
    [AutomaticRetry(Attempts = 0)]
    [DisplayName("Webhook Timeout Reaper — Rescue or Timeout Overdue Runs")]
    public async Task<int> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var overdueRuns = await _webhookRunStore.GetOverdueRunsAsync(nowUtc, cancellationToken);
        if (overdueRuns.Count == 0)
        {
            return 0;
        }

        _logger.LogWarning(
            "[WebhookTimeoutReaper] Found {Count} overdue in-flight webhook run(s).",
            overdueRuns.Count);

        var processedCount = 0;

        foreach (var run in overdueRuns)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Rescue check: if Apify actually succeeded and the webhook callback was dropped, complete normally!
            ApifyRunStatus? liveStatus = null;
            try
            {
                liveStatus = await _apifyClient.GetRunStatusAsync(run.RunId, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "[WebhookTimeoutReaper] Rescue status poll failed for overdue RunId {RunId}; proceeding with timeout.",
                    run.RunId);
            }

            if (liveStatus is not null &&
                string.Equals(liveStatus.Status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation(
                    "[WebhookTimeoutReaper] Rescued overdue RunId {RunId} (Apify reports SUCCEEDED); invoking WebhookCompletionProcessor.",
                    run.RunId);

                await _webhookHandler.HandleWebhookAsync(
                    new ApifyWebhookPayload(
                        EventType: "ACTOR.RUN.SUCCEEDED",
                        RunId: run.RunId,
                        DefaultDatasetId: string.IsNullOrWhiteSpace(liveStatus.DefaultDatasetId)
                            ? run.DefaultDatasetId
                            : liveStatus.DefaultDatasetId,
                        Status: "SUCCEEDED"),
                    queryCorrelationId: null,
                    cancellationToken);

                processedCount++;
                continue;
            }

            // Truly timed out: mark raw cache entries FAILED, transition run to TIMED_OUT, and resume ready jobs.
            var services = WebhookCompletionProcessor.ParseServiceNames(run.ServicesJson);
            var slotResult = TriggerTimeSlot.Create(run.TimeSlot);
            var timeoutReason = $"Webhook run '{run.RunId}' timed out after {run.TimeoutAtUtc:O} (last status: {liveStatus?.Status ?? "UNKNOWN"}).";

            if (slotResult.IsSuccess)
            {
                foreach (var service in services)
                {
                    await _distributedCache.MarkRawFailedAsync(
                        run.DataSourceId,
                        service,
                        run.EtDate,
                        slotResult.Value,
                        timeoutReason,
                        RawFailureCooldown,
                        cancellationToken: cancellationToken);
                }
            }

            var transitioned = await _webhookRunStore.MarkRunTimedOutAsync(run.RunId, timeoutReason, cancellationToken);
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

                _logger.LogWarning(
                    "[WebhookTimeoutReaper] Timed out RunId {RunId} and re-enqueued {ReadyJobCount} waiting job(s) for graceful degradation.",
                    run.RunId,
                    readyJobs.Count);
            }

            processedCount++;
        }

        return processedCount;
    }
}
