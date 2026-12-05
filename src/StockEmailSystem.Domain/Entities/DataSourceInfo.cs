namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Registered external data source mapped to PostgreSQL table "datasources".
/// CostPerRequest is nullable/internal for future API spend tracking and is never exposed in public catalogs.
/// </summary>
public sealed class DataSourceInfo
{
    public string DataSource { get; set; } = string.Empty;

    public decimal? CostPerRequest { get; set; }

    public ICollection<ServiceAllowedSource> AllowedForServices { get; set; } = new List<ServiceAllowedSource>();

    public PublicDataSourceCatalog? PublicCatalog { get; set; }

    public ICollection<UserSelectedSource> SelectedByUsers { get; set; } = new List<UserSelectedSource>();
}
