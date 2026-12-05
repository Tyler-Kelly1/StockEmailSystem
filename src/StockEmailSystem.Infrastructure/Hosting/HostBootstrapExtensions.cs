using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;

namespace StockEmailSystem.Infrastructure.Hosting;

/// <summary>
/// Shared configuration and Serilog bootstrap helpers for WebApi, ControlPlane, and JobWorker hosts.
/// Enforces Standards.md Rule #3 (appsettings.test.json / appsettings.production.json + .env overrides).
/// </summary>
public static class HostBootstrapExtensions
{
    public static Serilog.ILogger CreateBootstrapLogger() =>
        new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console()
            .CreateBootstrapLogger();

    public static IConfigurationBuilder AddStockEmailConfiguration(
        this IConfigurationBuilder configurationBuilder,
        IHostEnvironment environment,
        bool includeSesCredentials = false)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        ArgumentNullException.ThrowIfNull(environment);

        var isProduction = environment.IsProduction();
        var envFileName = isProduction ? "appsettings.production.json" : "appsettings.test.json";

        configurationBuilder
            .AddJsonFile(envFileName, optional: true, reloadOnChange: true)
            .AddEnvironmentVariables();

        var snapshot = configurationBuilder.Build();
        configurationBuilder.AddDotEnvMappedConfiguration(snapshot, isProduction, includeSesCredentials);

        return configurationBuilder;
    }

    public static IServiceCollection AddStockEmailSerilog(
        this IServiceCollection services,
        IConfiguration configuration,
        string logFilePrefix = "stock-email-")
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var enableFileSink = configuration.GetValue("Logging:EnableFileSink", true);

        services.AddSerilog((serviceProvider, loggerConfig) =>
        {
            loggerConfig
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
                .ReadFrom.Configuration(configuration)
                .ReadFrom.Services(serviceProvider)
                .Enrich.FromLogContext()
                .WriteTo.Console(
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}");

            if (enableFileSink)
            {
                loggerConfig.WriteTo.File(
                    path: Path.Combine(AppContext.BaseDirectory, "logs", $"{logFilePrefix}.log"),
                    rollingInterval: RollingInterval.Day,
                    fileSizeLimitBytes: 10 * 1024 * 1024,
                    rollOnFileSizeLimit: true,
                    retainedFileCountLimit: 3,
                    shared: true,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}");
            }
        });

        return services;
    }
}
