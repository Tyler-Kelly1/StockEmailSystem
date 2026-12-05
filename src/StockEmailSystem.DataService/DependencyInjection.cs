using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Clients.Arbitrary;
using StockEmailSystem.DataService.Clients.Databento;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.DataRequestSystem;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.DataSources;

namespace StockEmailSystem.DataService;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the stateless V3 DataService module: hard-typed IDataSourceClients, DeepSeek NLP,
    /// DataServiceResolver (raw PG LOCK GATE), and WebhookCompletionProcessor.
    /// Set <paramref name="registerPollingFallback"/> to true ONLY on ControlPlane.
    /// </summary>
    public static IServiceCollection AddDataServiceModule(
        this IServiceCollection services,
        IConfiguration configuration,
        bool registerPollingFallback = false)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.Configure<ApiKeysOptions>(configuration.GetSection(ApiKeysOptions.SectionName));
        services.Configure<DatabentoOptions>(configuration.GetSection(DatabentoOptions.SectionName));
        services.Configure<ApifyOptions>(configuration.GetSection(ApifyOptions.SectionName));
        services.Configure<DataSourcesOptions>(configuration.GetSection(DataSourcesOptions.SectionName));
        services.Configure<ModelSettings>(configuration.GetSection(ModelSettings.SectionName));

        // Override fallback prompt hash provider with the config-driven DataSources + ModelSettings version provider
        services.Replace(ServiceDescriptor.Singleton<IPromptVersionProvider, ConfigPromptVersionProvider>());

        // Hard-typed IDataSourceClient implementations + typed HTTP clients
        services.AddHttpClient<DatabentoClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<DatabentoOptions>>().Value;
            client.BaseAddress = new Uri(opts.BaseUrl.TrimEnd('/'));
        });
        services.AddScoped<IDatabentoClient>(sp => sp.GetRequiredService<DatabentoClient>());
        services.AddScoped<IDataSourceClient>(sp => sp.GetRequiredService<DatabentoClient>());

        services.AddHttpClient<ApifyClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<ApifyOptions>>().Value;
            client.BaseAddress = new Uri(opts.BaseUrl.TrimEnd('/'));
        });
        services.AddScoped<IApifyClient>(sp => sp.GetRequiredService<ApifyClient>());
        services.AddScoped<IDataSourceClient>(sp => sp.GetRequiredService<ApifyClient>());

        services.AddScoped<ArbitraryDataClient>();
        services.AddScoped<IDataSourceClient>(sp => sp.GetRequiredService<ArbitraryDataClient>());

        services.AddScoped<IDataRequestRouter, DataRequestRouter>();

        // Folded NLPService DeepSeek client
        services.AddHttpClient<IDeepSeekSummarizerClient, DeepSeekSummarizerClient>((sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<ModelSettings>>().Value;
            client.BaseAddress = new Uri(settings.BaseUrl.TrimEnd('/'));
        });

        services.AddScoped<IDataServiceResolver, DataServiceResolver>();
        services.AddScoped<IApifyWebhookHandler, WebhookCompletionProcessor>();

        if (registerPollingFallback)
        {
            services.AddHostedService<ApifyWebhookPollingService>();
        }

        return services;
    }
}
