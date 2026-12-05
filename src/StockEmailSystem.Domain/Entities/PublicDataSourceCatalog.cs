namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Subscriber-facing data source catalog metadata mapped to PostgreSQL table "public_datasources".
/// Deliberately omits internal pricing fields such as CostPerRequest.
/// </summary>
public sealed class PublicDataSourceCatalog
{
    public string DataSource { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string BadgeLabel { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public DataSourceInfo DataSourceInfo { get; set; } = null!;
}
