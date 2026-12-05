using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Infrastructure.Caching;
using StockEmailSystem.Infrastructure.Persistence;
using StockEmailSystem.Infrastructure.Persistence.Repositories;

namespace StockEmailSystem.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers PostgreSQL EF Core DbContext, NpgsqlDataSource, and V3 distributed cache / repositories.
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

        // Shared pooled NpgsqlDataSource for EF Core + atomic PG LOCK GATE / queue / webhook SQL commands
        services.TryAddSingleton(_ => NpgsqlDataSource.Create(connectionString));

        services.AddDbContext<StockEmailDbContext>((serviceProvider, options) =>
        {
            var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();
            options.UseNpgsql(dataSource);
        });

        // V3 distributed cache & repositories
        services.TryAddSingleton<IDistributedDataCache, PostgresDataSourceCache>();
        services.AddScoped<IWebhookRunStore, PostgresWebhookRunStore>();
        services.AddScoped<IEmailQueueRepository, EmailQueueRepository>();
        services.AddScoped<IPublicCatalogRepository, PublicCatalogRepository>();
        services.AddScoped<DevelopmentDataSeeder>();

        // Core schedule/user repositories
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserJobRepository, UserJobRepository>();
        services.AddScoped<IServiceCatalogRepository, ServiceCatalogRepository>();
        services.AddScoped<IDataSourceRepository, DataSourceRepository>();

        return services;
    }
}
