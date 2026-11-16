using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.DataService.Clients.Apify;

/// <summary>
/// Abstraction for starting asynchronous Apify sentiment actor runs and fetching completed dataset items.
/// </summary>
public interface IApifyClient
{
    /// <summary>
    /// Starts an asynchronous Apify actor run via POST /v2/acts/{actorId}/runs and returns the run metadata.
    /// Does not block waiting for the actor to finish; completion is signaled via the Apify Webhook.
    /// </summary>
    Task<ApifyRunInitiated> StartSentimentRunAsync(
        Guid correlationId,
        IReadOnlyList<TickerSymbol> tickers,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Queries GET /v2/actor-runs/{runId} to inspect current execution status for local polling fallback.
    /// </summary>
    Task<ApifyRunStatus?> GetRunStatusAsync(
        string runId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches the scraped sentiment dataset items from GET /v2/datasets/{datasetId}/items once the webhook signals completion.
    /// </summary>
    Task<IReadOnlyDictionary<TickerSymbol, SentimentPayload>> GetDatasetItemsAsync(
        string datasetId,
        CancellationToken cancellationToken = default);
}
