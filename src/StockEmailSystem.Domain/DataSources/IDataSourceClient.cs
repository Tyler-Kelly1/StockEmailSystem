using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Domain.DataSources;

/// <summary>
/// Hard-typed V2 contract implemented by every external data source client inside DataService.DataRequestSystem.
/// </summary>
public interface IDataSourceClient
{
    /// <summary>
    /// Injected configuration metadata (EndpointURL, LLM Summary Prompt, UsesWebhook, CacheTTL).
    /// </summary>
    DataSourceMetadata Metadata { get; }

    /// <summary>
    /// Returns true if this client can service the requested service identifier.
    /// </summary>
    bool CanHandleService(ServiceName service);

    /// <summary>
    /// Fetches raw JSON payloads for the requested services (or initiates an async webhook run when UsesWebhook is true).
    /// </summary>
    Task<DataSourceFetchBatchResult> FetchAsync(
        DataSourceFetchRequest request,
        CancellationToken cancellationToken = default);
}
