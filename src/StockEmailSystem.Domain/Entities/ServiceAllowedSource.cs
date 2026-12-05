namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Normalized legal service-to-data-source mapping stored in PostgreSQL table "service_allowed_sources".
/// Replaces hard-coded Accepts* boolean columns on "services".
/// </summary>
public sealed class ServiceAllowedSource
{
    public string Service { get; set; } = string.Empty;

    public string DataSource { get; set; } = string.Empty;

    public ServiceCatalogItem ServiceCatalogItem { get; set; } = null!;

    public DataSourceInfo DataSourceInfo { get; set; } = null!;
}
