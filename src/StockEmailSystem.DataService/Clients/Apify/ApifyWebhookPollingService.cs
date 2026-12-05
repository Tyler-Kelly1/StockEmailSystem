using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Abstractions;

namespace StockEmailSystem.DataService.Clients.Apify;

/// <summary>
/// Local development fallback watcher that polls durable PostgreSQL <see cref="IWebhookRunStore"/>
/// pending Apify runs when no public <see cref="ApifyOptions.WebhookCallbackUrl"/> is configured,
/// dispatching completed or timed-out runs through <see cref="IApifyWebhookHandler"/> automatically.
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

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ApifyOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ApifyWebhookPollingService> _logger;

    public ApifyWebhookPollingService(
        IServiceScopeFactory scopeFactory,
        IOptions<ApifyOptions> options,
        TimeProvider timeProvider,
        ILogger<ApifyWebhookPollingService> logger)
    {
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
            "ApifyWebhookPollingService active (no WebhookCallbackUrl configured). Polling durable PostgreSQL pending runs every {IntervalSeconds}s.",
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
        await using var scope = _scopeFactory.CreateAsyncScope();
        var webhookRunStore = scope.ServiceProvider.GetRequiredService<IWebhookRunStore>();
        var pendingRuns = await webhookRunStore.GetPendingRunsAsync(cancellationToken);
        if (pendingRuns.Count == 0)
        {
            return;
        }

        var apifyClient = scope.ServiceProvider.GetRequiredService<IApifyClient>();
        var webhookHandler = scope.ServiceProvider.GetRequiredService<IApifyWebhookHandler>();
        var now = _timeProvider.GetUtcNow();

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

                var isTimedOutLocally = now >= pending.TimeoutAtUtc;
                if (!TerminalStatuses.Contains(status.Status) && !isTimedOutLocally)
                {
                    _logger.LogDebug(
                        "Pending Apify run {RunId} is still in status {Status}.",
                        pending.RunId,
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
                    "[Apify Polling Fallback] Run {RunId} reached status {Status}; triggering webhook completion processor.",
                    pending.RunId,
                    resolvedStatus);

                var syntheticPayload = new ApifyWebhookPayload(
                    EventType: eventType,
                    RunId: pending.RunId,
                    DefaultDatasetId: string.IsNullOrWhiteSpace(status.DefaultDatasetId)
                        ? pending.DefaultDatasetId
                        : status.DefaultDatasetId,
                    Status: resolvedStatus);

                await webhookHandler.HandleWebhookAsync(
                    syntheticPayload,
                    queryCorrelationId: null,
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
                    "Failed while polling or resolving Apify run {RunId}.",
                    pending.RunId);
            }
        }
    }
}
