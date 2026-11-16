using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;

namespace StockEmailSystem.DataService.DataRequestSystem;

public interface IDataRequestRouter
{
    IDataSourceClient GetClient(string dataSourceId);

    IReadOnlyList<DataSourceMetadata> GetMetadataForSources(IReadOnlyList<string> dataSourceIds);
}

/// <summary>
/// Matches each requested DataSourceId to its hard-typed IDataSourceClient implementation.
/// </summary>
public sealed class DataRequestRouter : IDataRequestRouter
{
    private readonly IReadOnlyDictionary<string, IDataSourceClient> _clientsById;

    public DataRequestRouter(IEnumerable<IDataSourceClient> clients)
    {
        var map = new Dictionary<string, IDataSourceClient>(StringComparer.OrdinalIgnoreCase);
        foreach (var client in clients)
        {
            map[client.Metadata.DataSourceId] = client;
        }

        _clientsById = map;
    }

    public IDataSourceClient GetClient(string dataSourceId)
    {
        var canonical = DataSourceIds.NormalizeCanonical(dataSourceId) ?? dataSourceId;
        if (!_clientsById.TryGetValue(canonical, out var client))
        {
            throw new InvalidOperationException(
                $"No hard-typed IDataSourceClient is registered for dataSource '{dataSourceId}'.");
        }

        return client;
    }

    public IReadOnlyList<DataSourceMetadata> GetMetadataForSources(IReadOnlyList<string> dataSourceIds) =>
        dataSourceIds
            .Select(id => GetClient(id).Metadata)
            .OrderBy(m => m.DataSourceId, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
