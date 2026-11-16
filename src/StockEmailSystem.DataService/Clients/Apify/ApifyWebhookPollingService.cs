using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.Ingestion;

namespace StockEmailSystem.DataService.Clients.Apify;

/// <summary>
/// Local development fallback watcher that polls pending Apify actor runs when no public
/// <see cref="ApifyOptions.WebhookCallbackUrl"/> is configured, dispatching completed runs
/// through <see cref="IApifyWebhookHandler"/> automatically.
/// </summary>
public sealed class ApifyWebhookPollingService : BackgroundService
{
    private static readonly HashSet<string> TerminalStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "SUCCEEDED",
        "FAILED",
        "TIMED-OUT",
        "ABORTED"
    };

    private readonly IApifyInFlightRunStore _inFlightRunStore;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ApifyOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ApifyWebhookPollingService> _logger;

    public ApifyWebhookPollingService(
        IApifyInFlightRunStore inFlightRunStore,
        IServiceScopeFactory scopeFactory,
        IOptions<ApifyOptions> options,
        TimeProvider timeProvider,
        ILogger<ApifyWebhookPollingService> logger)
    {
        _inFlightRunStore = inFlightRunStore;
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.EnablePollingFallback || !string.IsNullOrWhiteSpace(_options.WebhookCallbackUrl))
        {
            _logger.LogInformation(
                "ApifyWebhookPollingService disabled because WebhookCallbackUrl is configured or EnablePollingFallback is false.");
            return;
        }

        var pollInterval = TimeSpan.FromSeconds(Math.Clamp(_options.PollIntervalSeconds, 1, 60));
        _logger.LogInformation(
            "ApifyWebhookPollingService active (no WebhookCallbackUrl configured). Polling pending runs every {IntervalSeconds}s.",
            pollInterval.TotalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(pollInterval, _timeProvider, stoppingToken);
                await PollPendingRunsOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in ApifyWebhookPollingService polling loop.");
            }
        }
    }

    public async Task PollPendingRunsOnceAsync(CancellationToken cancellationToken = default)
    {
        var pendingRuns = _inFlightRunStore.GetPendingRuns();
        if (pendingRuns.Count == 0)
        {
            return;
        }

        var timeout = TimeSpan.FromSeconds(Math.Max(10, _options.WebhookTimeoutSeconds));
        var now = _timeProvider.GetUtcNow();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var apifyClient = scope.ServiceProvider.GetRequiredService<IApifyClient>();
        var webhookHandler = scope.ServiceProvider.GetRequiredService<IApifyWebhookHandler>();

        foreach (var pending in pendingRuns)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var status = await apifyClient.GetRunStatusAsync(pending.RunId, cancellationToken);
                if (status is null)
                {
                    continue;
                }

                var isTimedOutLocally = (now - pending.RegisteredAtUtc) >= timeout;
                if (!TerminalStatuses.Contains(status.Status) && !isTimedOutLocally)
                {
                    _logger.LogDebug(
                        "Pending Apify run {RunId} (CorrelationId: {CorrelationId}) is still in status {Status}.",
                        pending.RunId,
                        pending.CorrelationId,
                        status.Status);
                    continue;
                }

                var resolvedStatus = TerminalStatuses.Contains(status.Status)
                    ? status.Status
                    : "TIMED-OUT";

                var eventType = string.Equals(resolvedStatus, "SUCCEEDED", StringComparison.OrdinalIgnoreCase)
                    ? "ACTOR.RUN.SUCCEEDED"
                    : $"ACTOR.RUN.{resolvedStatus.Replace('-', '_')}";

                _logger.LogInformation(
                    "[Apify Polling Fallback] Run {RunId} (CorrelationId: {CorrelationId}) reached status {Status}; triggering webhook handler.",
                    pending.RunId,
                    pending.CorrelationId,
                    resolvedStatus);

                var syntheticPayload = new ApifyWebhookPayload(
                    EventType: eventType,
                    RunId: pending.RunId,
                    CorrelationId: pending.CorrelationId,
                    DefaultDatasetId: string.IsNullOrWhiteSpace(status.DefaultDatasetId)
                        ? pending.DefaultDatasetId
                        : status.DefaultDatasetId,
                    Status: resolvedStatus);

                await webhookHandler.HandleWebhookAsync(
                    syntheticPayload,
                    pending.CorrelationId,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed while polling or resolving Apify run {RunId} for CorrelationId {CorrelationId}.",
                    pending.RunId,
                    pending.CorrelationId);
            }
        }
    }
}
