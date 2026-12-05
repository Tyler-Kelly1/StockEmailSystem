using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Domain.Abstractions;

/// <summary>
/// Read-only repository for subscriber-facing catalog endpoints (/api/catalog/*).
/// </summary>
public interface IPublicCatalogRepository
{
    Task<IReadOnlyList<PublicServiceCatalog>> GetPublicServicesAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PublicDataSourceCatalog>> GetPublicDataSourcesAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetCompatibilityMapAsync(
        CancellationToken cancellationToken = default);
}
