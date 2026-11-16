using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Internal service catalog row mapped to PostgreSQL table "services".
/// Defines which data sources are legal for a given service. Not exposed via DBAccessor.
/// </summary>
public sealed class ServiceCatalogItem
{
    public string Service { get; set; } = string.Empty;

    public bool AcceptsDatabento { get; set; }

    public bool AcceptsApifySentiment { get; set; }

    public bool AcceptsArbitraryDataClient { get; set; }

    public ICollection<UserSelectedService> SelectedByUsers { get; set; } = new List<UserSelectedService>();

    public bool AcceptsDataSource(string dataSource) =>
        dataSource switch
        {
            var s when string.Equals(s, DataSourceIds.Databento, StringComparison.OrdinalIgnoreCase) => AcceptsDatabento,
            var s when string.Equals(s, DataSourceIds.ApifySentiment, StringComparison.OrdinalIgnoreCase) => AcceptsApifySentiment,
            var s when string.Equals(s, DataSourceIds.ArbitraryDataClient, StringComparison.OrdinalIgnoreCase) => AcceptsArbitraryDataClient,
            _ => false
        };
}
