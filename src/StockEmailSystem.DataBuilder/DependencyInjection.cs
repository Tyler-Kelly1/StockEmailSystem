using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockEmailSystem.DataBuilder.Aggregation;
using StockEmailSystem.Domain.Abstractions;

namespace StockEmailSystem.DataBuilder;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the real DataBuilder module (DigestExecutionStore, DataBuilderOrchestrator)
    /// via interface-driven Dependency Injection.
    /// </summary>
    public static IServiceCollection AddDataBuilderModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IDigestExecutionStore, DigestExecutionStore>();

        // Register real DataBuilderOrchestrator for IDataBuilderOrchestrator
        services.AddScoped<IDataBuilderOrchestrator, DataBuilderOrchestrator>();

        return services;
    }
}
