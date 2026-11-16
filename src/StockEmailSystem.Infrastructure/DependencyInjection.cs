using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Infrastructure.Caching;
using StockEmailSystem.Infrastructure.Persistence;
using StockEmailSystem.Infrastructure.Persistence.Repositories;

namespace StockEmailSystem.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers PostgreSQL EF Core DbContext, repositories, and the in-memory IDataSourceCache via DI.
    /// </summary>
    public static IServiceCollection AddInfrastructureModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "PostgreSQL connection string is not configured under 'ConnectionStrings:Postgres'.");
        }

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IPromptVersionProvider, FallbackPromptVersionProvider>();
        services.TryAddSingleton<IDataSourceCache, InMemoryDataSourceCache>();

        services.AddDbContext<StockEmailDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserJobRepository, UserJobRepository>();
        services.AddScoped<IServiceCatalogRepository, ServiceCatalogRepository>();
        services.AddScoped<IDataSourceRepository, DataSourceRepository>();

        return services;
    }
}
