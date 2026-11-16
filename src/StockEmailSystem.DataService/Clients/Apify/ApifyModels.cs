using System.Text.Json.Serialization;

namespace StockEmailSystem.DataService.Clients.Apify;

/// <summary>
/// Request payload for initiating the Apify stock-sentiment-intelligence actor (matches inputSchema in SnetimentSchema.txt).
/// </summary>
public sealed record ApifyActorInputRequest(
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("tickers")] IReadOnlyList<string> Tickers,
    [property: JsonPropertyName("maxResults")] int MaxResults = 50,
    [property: JsonPropertyName("includeCrypto")] bool IncludeCrypto = false);

/// <summary>
/// Response envelope returned by POST /v2/acts/{actorId}/runs (matches runsResponseSchema in SnetimentSchema.txt).
/// </summary>
public sealed record ApifyRunResponseEnvelope(
    [property: JsonPropertyName("data")] ApifyRunData? Data);

public sealed record ApifyRunData(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("actId")] string? ActId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("defaultDatasetId")] string DefaultDatasetId,
    [property: JsonPropertyName("startedAt")] DateTimeOffset? StartedAt,
    [property: JsonPropertyName("finishedAt")] DateTimeOffset? FinishedAt);

/// <summary>
/// Represents an initiated asynchronous Apify actor run awaiting webhook completion.
/// </summary>
public sealed record ApifyRunInitiated(
    string RunId,
    string DefaultDatasetId,
    string Status);

/// <summary>
/// Current status snapshot returned by GET /v2/actor-runs/{runId}.
/// </summary>
public sealed record ApifyRunStatus(
    string RunId,
    string Status,
    string DefaultDatasetId);

/// <summary>
/// Dataset item returned by GET /v2/datasets/{datasetId}/items (matches SentimentDatasetItemSample.json).
/// </summary>
public sealed record ApifySentimentDatasetItem(
    [property: JsonPropertyName("ticker")] string? Ticker,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("rank")] int Rank,
    [property: JsonPropertyName("mentions_24h")] int Mentions24h,
    [property: JsonPropertyName("upvotes_24h")] int Upvotes24h,
    [property: JsonPropertyName("rank_24h_ago")] int? Rank24hAgo,
    [property: JsonPropertyName("mentions_24h_ago")] int? Mentions24hAgo,
    [property: JsonPropertyName("mention_change_pct")] decimal MentionChangePct,
    [property: JsonPropertyName("rank_change")] int RankChange,
    [property: JsonPropertyName("engagement_ratio")] decimal EngagementRatio,
    [property: JsonPropertyName("sentiment_signal")] string? SentimentSignal,
    [property: JsonPropertyName("source")] string? Source,
    [property: JsonPropertyName("scraped_at")] DateTimeOffset? ScrapedAt);

/// <summary>
/// Webhook callback payload sent by Apify when an actor run finishes (or posted via Swagger during testing).
/// Supports both Apify's standard webhook resource structure and direct top-level properties.
/// </summary>
public sealed record ApifyWebhookPayload(
    [property: JsonPropertyName("eventType")] string? EventType = "ACTOR.RUN.SUCCEEDED",
    [property: JsonPropertyName("runId")] string? RunId = null,
    [property: JsonPropertyName("correlationId")] Guid? CorrelationId = null,
    [property: JsonPropertyName("defaultDatasetId")] string? DefaultDatasetId = null,
    [property: JsonPropertyName("status")] string? Status = "SUCCEEDED",
    [property: JsonPropertyName("eventData")] ApifyWebhookEventData? EventData = null,
    [property: JsonPropertyName("resource")] ApifyRunData? Resource = null)
{
    public string? ResolvedRunId =>
        !string.IsNullOrWhiteSpace(RunId) ? RunId
        : !string.IsNullOrWhiteSpace(Resource?.Id) ? Resource.Id
        : EventData?.ActorRunId;

    public string? ResolvedDatasetId =>
        !string.IsNullOrWhiteSpace(DefaultDatasetId) ? DefaultDatasetId
        : Resource?.DefaultDatasetId;

    public string ResolvedStatus =>
        !string.IsNullOrWhiteSpace(Resource?.Status) ? Resource.Status
        : !string.IsNullOrWhiteSpace(Status) ? Status
        : "SUCCEEDED";
}

public sealed record ApifyWebhookEventData(
    [property: JsonPropertyName("actorId")] string? ActorId,
    [property: JsonPropertyName("actorRunId")] string? ActorRunId);

/// <summary>
/// Signal delivered to the awaiting DataServiceOrchestrator once the Apify webhook completes.
/// </summary>
public sealed record ApifyWebhookCompletion(
    string RunId,
    Guid CorrelationId,
    string DatasetId,
    string Status,
    DateTimeOffset CompletedAtUtc);
