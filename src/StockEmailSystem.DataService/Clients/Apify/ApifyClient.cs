using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.DataService.Clients.Apify;

/// <summary>
/// Hard-typed ApifySentiment IDataSourceClient implementation (UsesWebhook = true).
/// Initiates async runs via /runs and retrieves dataset items once the webhook completes.
/// </summary>
public sealed class ApifyClient : IApifyClient, IDataSourceClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly HttpClient _httpClient;
    private readonly ApiKeysOptions _apiKeys;
    private readonly ApifyOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ApifyClient> _logger;

    public ApifyClient(
        HttpClient httpClient,
        IOptions<ApiKeysOptions> apiKeys,
        IOptions<ApifyOptions> options,
        IOptions<DataSourcesOptions> dataSourcesOptions,
        TimeProvider timeProvider,
        ILogger<ApifyClient> logger)
    {
        _httpClient = httpClient;
        _apiKeys = apiKeys.Value;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;

        var dsSettings = dataSourcesOptions.Value.ApifySentiment;
        Metadata = new DataSourceMetadata(
            DataSourceId: DataSourceIds.ApifySentiment,
            EndpointUrl: dsSettings.EndpointUrl,
            LlmSummaryPrompt: dsSettings.LlmSummaryPrompt,
            UsesWebhook: dsSettings.UsesWebhook,
            CacheTtl: TimeSpan.FromMinutes(Math.Clamp(dsSettings.CacheTtlMinutes, 1, 1380)));
    }

    public DataSourceMetadata Metadata { get; }

    public bool CanHandleService(ServiceName service) => service.TryExtractTicker(out _);

    public async Task<DataSourceFetchBatchResult> FetchAsync(
        DataSourceFetchRequest request,
        CancellationToken cancellationToken = default)
    {
        var tickers = new List<TickerSymbol>();
        foreach (var service in request.Services)
        {
            if (service.TryExtractTicker(out var ticker))
            {
                tickers.Add(ticker);
            }
        }

        if (tickers.Count == 0)
        {
            return new DataSourceFetchBatchResult(new Dictionary<ServiceName, DataSourceRawPayload>());
        }

        var initiated = await StartSentimentRunAsync(request.CorrelationId, tickers, cancellationToken);
        return new DataSourceFetchBatchResult(
            CompletedPayloads: new Dictionary<ServiceName, DataSourceRawPayload>(),
            PendingWebhookRunId: initiated.RunId,
            PendingDefaultDatasetId: initiated.DefaultDatasetId);
    }

    public async Task<ApifyRunInitiated> StartSentimentRunAsync(
        Guid correlationId,
        IReadOnlyList<TickerSymbol> tickers,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_apiKeys.ApifyTickerSentiment))
        {
            throw new InvalidOperationException(
                "Apify API token is not configured under 'ApiKeys:ApifyTickerSentiment' in appsettings.");
        }

        var tickerStrings = tickers.Select(t => t.Value).ToList();
        var input = new ApifyActorInputRequest(
            Mode: "specific_tickers",
            Tickers: tickerStrings,
            MaxResults: Math.Max(tickerStrings.Count, 10),
            IncludeCrypto: false);

        var queryBuilder = new StringBuilder(
            $"/v2/acts/{Uri.EscapeDataString(_options.ActorId)}/runs?token={Uri.EscapeDataString(_apiKeys.ApifyTickerSentiment)}");

        if (!string.IsNullOrWhiteSpace(_options.WebhookCallbackUrl))
        {
            var callbackWithCorrelation = _options.WebhookCallbackUrl.Contains('?', StringComparison.Ordinal)
                ? $"{_options.WebhookCallbackUrl}&correlationId={correlationId}"
                : $"{_options.WebhookCallbackUrl}?correlationId={correlationId}";

            var webhookEntry = new Dictionary<string, object?>
            {
                ["eventTypes"] = new[] { "ACTOR.RUN.SUCCEEDED", "ACTOR.RUN.FAILED", "ACTOR.RUN.TIMED_OUT", "ACTOR.RUN.ABORTED" },
                ["requestUrl"] = callbackWithCorrelation
            };

            if (!string.IsNullOrWhiteSpace(_options.WebhookSecret))
            {
                webhookEntry["headersTemplate"] = JsonSerializer.Serialize(new Dictionary<string, string>
                {
                    ["X-Apify-Webhook-Secret"] = _options.WebhookSecret.Trim()
                });
            }

            var webhooksBase64 = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new[] { webhookEntry })));
            queryBuilder.Append($"&webhooks={Uri.EscapeDataString(webhooksBase64)}");
        }

        _logger.LogInformation(
            "Starting async Apify actor run ({ActorId}) for CorrelationId {CorrelationId} with tickers [{Tickers}]",
            _options.ActorId,
            correlationId,
            string.Join(", ", tickerStrings));

        using var response = await _httpClient.PostAsJsonAsync(
            queryBuilder.ToString(),
            input,
            JsonOptions,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var envelope = await response.Content.ReadFromJsonAsync<ApifyRunResponseEnvelope>(
            JsonOptions,
            cancellationToken);

        if (envelope?.Data is null || string.IsNullOrWhiteSpace(envelope.Data.Id))
        {
            throw new InvalidOperationException("Apify /runs endpoint returned an empty run response.");
        }

        _logger.LogInformation(
            "Apify actor run initiated: RunId={RunId}, DefaultDatasetId={DatasetId}, Status={Status}",
            envelope.Data.Id,
            envelope.Data.DefaultDatasetId,
            envelope.Data.Status);

        return new ApifyRunInitiated(
            RunId: envelope.Data.Id,
            DefaultDatasetId: envelope.Data.DefaultDatasetId,
            Status: envelope.Data.Status);
    }

    public async Task<ApifyRunStatus?> GetRunStatusAsync(
        string runId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        if (string.IsNullOrWhiteSpace(_apiKeys.ApifyTickerSentiment))
        {
            throw new InvalidOperationException(
                "Apify API token is not configured under 'ApiKeys:ApifyTickerSentiment' in appsettings.");
        }

        var requestUri =
            $"/v2/actor-runs/{Uri.EscapeDataString(runId)}?token={Uri.EscapeDataString(_apiKeys.ApifyTickerSentiment)}";

        using var response = await _httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var envelope = await response.Content.ReadFromJsonAsync<ApifyRunResponseEnvelope>(
            JsonOptions,
            cancellationToken);

        if (envelope?.Data is null || string.IsNullOrWhiteSpace(envelope.Data.Id))
        {
            return null;
        }

        return new ApifyRunStatus(
            RunId: envelope.Data.Id,
            Status: envelope.Data.Status,
            DefaultDatasetId: envelope.Data.DefaultDatasetId);
    }

    public async Task<IReadOnlyDictionary<TickerSymbol, SentimentPayload>> GetDatasetItemsAsync(
        string datasetId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(datasetId);

        if (string.IsNullOrWhiteSpace(_apiKeys.ApifyTickerSentiment))
        {
            throw new InvalidOperationException(
                "Apify API token is not configured under 'ApiKeys:ApifyTickerSentiment' in appsettings.");
        }

        var requestUri =
            $"/v2/datasets/{Uri.EscapeDataString(datasetId)}/items?token={Uri.EscapeDataString(_apiKeys.ApifyTickerSentiment)}&format=json";

        _logger.LogInformation("Fetching completed Apify sentiment dataset items from DatasetId {DatasetId}", datasetId);

        using var response = await _httpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        var items = await response.Content.ReadFromJsonAsync<List<ApifySentimentDatasetItem>>(
            JsonOptions,
            cancellationToken) ?? [];

        var results = new Dictionary<TickerSymbol, SentimentPayload>();
        foreach (var item in items)
        {
            var tickerResult = TickerSymbol.Create(item.Ticker);
            if (tickerResult.IsFailure)
            {
                continue;
            }

            results[tickerResult.Value] = new SentimentPayload(
                Ticker: tickerResult.Value,
                Name: item.Name ?? tickerResult.Value.Value,
                Rank: item.Rank,
                Mentions24h: item.Mentions24h,
                Upvotes24h: item.Upvotes24h,
                Rank24hAgo: item.Rank24hAgo,
                Mentions24hAgo: item.Mentions24hAgo,
                MentionChangePercent: item.MentionChangePct,
                RankChange: item.RankChange,
                EngagementRatio: item.EngagementRatio,
                SentimentSignal: string.IsNullOrWhiteSpace(item.SentimentSignal) ? "NEUTRAL" : item.SentimentSignal,
                Source: item.Source ?? "all-stocks",
                ScrapedAtUtc: item.ScrapedAt ?? _timeProvider.GetUtcNow());
        }

        _logger.LogInformation(
            "Retrieved {Count} sentiment records from Apify DatasetId {DatasetId}.",
            results.Count,
            datasetId);

        return results;
    }
}
