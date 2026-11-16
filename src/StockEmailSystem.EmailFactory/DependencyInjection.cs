using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.EmailFactory.Configuration;
using StockEmailSystem.EmailFactory.Delivery;
using StockEmailSystem.EmailFactory.Orchestration;
using StockEmailSystem.EmailFactory.Rendering;

namespace StockEmailSystem.EmailFactory;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the EmailFactory module (MimeKit rendering, archival .eml writer, and Amazon SES v2 SDK delivery)
    /// via interface-driven Dependency Injection.
    /// </summary>
    public static IServiceCollection AddEmailFactoryModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<EmailFactoryOptions>()
            .Bind(configuration.GetSection(EmailFactoryOptions.SectionName));

        services
            .AddOptions<AwsSesSettings>()
            .Bind(configuration.GetSection(AwsSesSettings.SectionName))
            .PostConfigure(ses =>
            {
                if (string.IsNullOrWhiteSpace(configuration[$"{AwsSesSettings.SectionName}:Region"]))
                {
                    var envRegion = configuration["AWS_SES_REGION"]
                        ?? configuration["AWS_REGION"]
                        ?? configuration["AwsSes:Region"];
                    if (!string.IsNullOrWhiteSpace(envRegion))
                    {
                        ses.Region = envRegion;
                    }
                }

                if (string.IsNullOrWhiteSpace(ses.AccessKeyId))
                {
                    ses.AccessKeyId = configuration["AWS_ACCESS_KEY_ID"]
                        ?? configuration["AwsSes:AccessKeyId"]
                        ?? string.Empty;
                }

                if (string.IsNullOrWhiteSpace(ses.SecretAccessKey))
                {
                    ses.SecretAccessKey = configuration["AWS_SECRET_ACCESS_KEY"]
                        ?? configuration["AwsSes:SecretAccessKey"]
                        ?? string.Empty;
                }
            });

        services.TryAddSingleton<IMimeDigestBuilder, MimeDigestBuilder>();
        services.TryAddSingleton<IEmailFileWriter, FileSystemEmailWriter>();
        services.TryAddSingleton<IEmailDeliveryClient, SesV2EmailDeliveryClient>();
        services.AddScoped<IEmailFactoryOrchestrator, EmailFactoryOrchestrator>();

        return services;
    }
}
