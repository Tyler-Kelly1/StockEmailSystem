namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Internal service catalog row mapped to PostgreSQL table "services".
/// Defines which data sources are legal for a given service via <see cref="AllowedSources"/>.
/// </summary>
public sealed class ServiceCatalogItem
{
    public string Service { get; set; } = string.Empty;

    public ICollection<ServiceAllowedSource> AllowedSources { get; set; } = new List<ServiceAllowedSource>();

    public PublicServiceCatalog? PublicCatalog { get; set; }

    public ICollection<UserSelectedService> SelectedByUsers { get; set; } = new List<UserSelectedService>();

    public bool AcceptsDataSource(string dataSource)
    {
        if (string.IsNullOrWhiteSpace(dataSource))
        {
            return false;
        }

        var trimmed = dataSource.Trim();
        return AllowedSources.Any(s => string.Equals(s.DataSource, trimmed, StringComparison.OrdinalIgnoreCase));
    }
}
