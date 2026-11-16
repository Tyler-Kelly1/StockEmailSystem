using Microsoft.Extensions.DependencyInjection;
using StockEmailSystem.DBAccessor.Services;

namespace StockEmailSystem.DBAccessor;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the temporary DBAccessor developer CRUD module via Dependency Injection.
    /// </summary>
    public static IServiceCollection AddDbAccessorModule(this IServiceCollection services)
    {
        services.AddScoped<IDbAccessorService, DbAccessorService>();
        return services;
    }
}
