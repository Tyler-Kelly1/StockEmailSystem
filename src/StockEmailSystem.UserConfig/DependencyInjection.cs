using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockEmailSystem.UserConfig.Endpoints;
using StockEmailSystem.UserConfig.Security;
using StockEmailSystem.UserConfig.Services;

namespace StockEmailSystem.UserConfig;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the subscriber-facing UserConfigService + JobFactory + Dual CSRF services.
    /// </summary>
    public static IServiceCollection AddUserConfigModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICsrfCookieService, CsrfCookieService>();
        services.AddScoped<IJobFactoryService, JobFactoryService>();
        return services;
    }

    /// <summary>
    /// Maps all authenticated and auth-transition subscriber endpoints strictly under /api/*.
    /// </summary>
    public static IEndpointRouteBuilder MapUserConfigEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAuthEndpoints();
        app.MapAccountEndpoints();
        app.MapCatalogEndpoints();
        app.MapDigestEndpoints();
        app.MapHistoryEndpoints();
        return app;
    }
}
