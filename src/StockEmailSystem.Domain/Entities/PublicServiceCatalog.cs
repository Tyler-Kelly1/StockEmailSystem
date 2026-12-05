namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Subscriber-facing catalog metadata mapped to PostgreSQL table "public_services".
/// </summary>
public sealed class PublicServiceCatalog
{
    public string Service { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public ServiceCatalogItem ServiceCatalogItem { get; set; } = null!;
}
