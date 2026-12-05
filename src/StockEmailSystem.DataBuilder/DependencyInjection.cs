using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockEmailSystem.DataBuilder.Workers;
using StockEmailSystem.Domain.Abstractions;

namespace StockEmailSystem.DataBuilder;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the stateless V3 JobServiceWorker ("1 Job Service = 1 Job = 1 Email").
    /// </summary>
    public static IServiceCollection AddDataBuilderModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IJobServiceWorker, JobServiceWorker>();
        return services;
    }
}
