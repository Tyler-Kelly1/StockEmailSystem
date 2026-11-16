using StockEmailSystem.DataService.Clients.Apify;

namespace StockEmailSystem.DataService.Ingestion;

/// <summary>
/// Handles incoming Apify webhook callbacks by completing the matching in-flight ingestion run,
/// writing raw + LLM combination reports to IDataSourceCache, and signaling DataBuilder.
/// </summary>
public interface IApifyWebhookHandler
{
    Task<WebhookProcessingResult> HandleWebhookAsync(
        ApifyWebhookPayload payload,
        Guid? queryCorrelationId = null,
        CancellationToken cancellationToken = default);
}

public sealed record WebhookProcessingResult(
    bool Matched,
    string? RunId,
    Guid? CorrelationId,
    string Status,
    int CorrelatedServiceCount);
