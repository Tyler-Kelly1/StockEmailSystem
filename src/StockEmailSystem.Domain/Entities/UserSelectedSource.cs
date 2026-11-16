namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Granular data source enabled for a specific user job and service, mapped to PostgreSQL table "user_selected_sources".
/// </summary>
public sealed class UserSelectedSource
{
    public Guid Uuid { get; set; }

    public Guid JobId { get; set; }

    public string Service { get; set; } = string.Empty;

    public string DataSource { get; set; } = string.Empty;

    public UserSelectedService SelectedService { get; set; } = null!;

    public DataSourceInfo DataSourceInfo { get; set; } = null!;
}
