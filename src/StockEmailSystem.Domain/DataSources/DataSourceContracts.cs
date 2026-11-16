using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.Domain.DataSources;

public sealed record DataSourceMetadata(
    string DataSourceId,
    string EndpointUrl,
    string LlmSummaryPrompt,
    bool UsesWebhook,
    TimeSpan CacheTtl);

public sealed record DataSourceFetchRequest(
    Guid CorrelationId,
    DateOnly EtDate,
    TriggerTimeSlot TimeSlot,
    IReadOnlyList<ServiceName> Services);

public sealed record DataSourceRawPayload(
    string DataSourceId,
    ServiceName Service,
    DateOnly EtDate,
    TriggerTimeSlot TimeSlot,
    string RawJson,
    DateTimeOffset FetchedAtUtc,
    StockPriceSnapshot? PriceSnapshot = null,
    SentimentPayload? Sentiment = null,
    ArbitraryDataPayload? ArbitraryData = null);

public sealed record DataSourceFetchBatchResult(
    IReadOnlyDictionary<ServiceName, DataSourceRawPayload> CompletedPayloads,
    string? PendingWebhookRunId = null,
    string? PendingDefaultDatasetId = null)
{
    public bool IsAwaitingWebhook => !string.IsNullOrWhiteSpace(PendingWebhookRunId);
}
