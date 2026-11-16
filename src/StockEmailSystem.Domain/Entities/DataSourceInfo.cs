namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Registered external data source mapped to PostgreSQL table "datasources".
/// CostPerRequest is nullable/internal for future API spend tracking.
/// </summary>
public sealed class DataSourceInfo
{
    public string DataSource { get; set; } = string.Empty;

    public decimal? CostPerRequest { get; set; }

    public ICollection<UserSelectedSource> SelectedByUsers { get; set; } = new List<UserSelectedSource>();
}
