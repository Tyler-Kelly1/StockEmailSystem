using Microsoft.EntityFrameworkCore;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only PostgreSQL repository serving subscriber-facing public catalogs and legal compatibility maps.
/// </summary>
public sealed class PublicCatalogRepository : IPublicCatalogRepository
{
    private readonly StockEmailDbContext _dbContext;

    public PublicCatalogRepository(StockEmailDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<PublicServiceCatalog>> GetPublicServicesAsync(
        CancellationToken cancellationToken = default) =>
        await _dbContext.PublicServices
            .AsNoTracking()
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.DisplayName)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PublicDataSourceCatalog>> GetPublicDataSourcesAsync(
        CancellationToken cancellationToken = default) =>
        await _dbContext.PublicDataSources
            .AsNoTracking()
            .OrderBy(d => d.SortOrder)
            .ThenBy(d => d.DisplayName)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetCompatibilityMapAsync(
        CancellationToken cancellationToken = default)
    {
        var pairs = await _dbContext.ServiceAllowedSources
            .AsNoTracking()
            .OrderBy(x => x.Service)
            .ThenBy(x => x.DataSource)
            .ToListAsync(cancellationToken);

        return pairs
            .GroupBy(x => x.Service, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<string>)g.Select(x => x.DataSource).ToList(),
                StringComparer.OrdinalIgnoreCase);
    }
}
