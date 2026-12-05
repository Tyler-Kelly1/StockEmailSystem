namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Service enabled for a specific user job, mapped to PostgreSQL table "user_selected_services".
/// </summary>
public sealed class UserSelectedService
{
    public Guid Uuid { get; set; }

    public Guid JobId { get; set; }

    public string Service { get; set; } = string.Empty;

    public int DisplayOrder { get; set; }

    public UserJob Job { get; set; } = null!;

    public ServiceCatalogItem ServiceCatalogItem { get; set; } = null!;

    public ICollection<UserSelectedSource> SelectedSources { get; set; } = new List<UserSelectedSource>();
}
