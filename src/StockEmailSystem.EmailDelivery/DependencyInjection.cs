using Amazon;
using Amazon.Runtime;
using Amazon.SimpleEmailV2;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.EmailDelivery.Configuration;
using StockEmailSystem.EmailDelivery.Delivery;
using StockEmailSystem.EmailDelivery.Queue;

namespace StockEmailSystem.EmailDelivery;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Control-Plane EmailDelivery module: singleton Amazon SES v2 client,
    /// centralized TokenBucketRateLimiter, and Release Gate service.
    /// Must ONLY be registered in ControlPlane (never in JobWorker or WebApi).
    /// </summary>
    public static IServiceCollection AddEmailDeliveryModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);

        services
            .AddOptions<EmailDeliveryOptions>()
            .Bind(configuration.GetSection(EmailDeliveryOptions.SectionName));

        services
            .AddOptions<AwsSesSettings>()
            .Bind(configuration.GetSection(AwsSesSettings.SectionName))
            .PostConfigure(ses =>
            {
                if (string.IsNullOrWhiteSpace(configuration[$"{AwsSesSettings.SectionName}:Region"]))
                {
                    var fallbackRegion = configuration["EmailFactory:Ses:Region"]
                        ?? configuration["AWS_SES_REGION"]
                        ?? configuration["AWS_REGION"]
                        ?? configuration["AwsSes:Region"];
                    if (!string.IsNullOrWhiteSpace(fallbackRegion))
                    {
                        ses.Region = fallbackRegion.Trim();
                    }
                }

                if (string.IsNullOrWhiteSpace(ses.AccessKeyId))
                {
                    ses.AccessKeyId = (configuration["EmailFactory:Ses:AccessKeyId"]
                        ?? configuration["AWS_ACCESS_KEY_ID"]
                        ?? configuration["AwsSes:AccessKeyId"]
                        ?? string.Empty).Trim();
                }

                if (string.IsNullOrWhiteSpace(ses.SecretAccessKey))
                {
                    ses.SecretAccessKey = (configuration["EmailFactory:Ses:SecretAccessKey"]
                        ?? configuration["AWS_SECRET_ACCESS_KEY"]
                        ?? configuration["AwsSes:SecretAccessKey"]
                        ?? string.Empty).Trim();
                }
            });

        services.TryAddSingleton<IAmazonSimpleEmailServiceV2>(sp =>
        {
            var ses = sp.GetRequiredService<IOptions<AwsSesSettings>>().Value;
            var region = RegionEndpoint.GetBySystemName(string.IsNullOrWhiteSpace(ses.Region) ? "us-east-1" : ses.Region);

            if (!string.IsNullOrWhiteSpace(ses.AccessKeyId) && !string.IsNullOrWhiteSpace(ses.SecretAccessKey))
            {
                return new AmazonSimpleEmailServiceV2Client(
                    new BasicAWSCredentials(ses.AccessKeyId, ses.SecretAccessKey),
                    region);
            }

            return new AmazonSimpleEmailServiceV2Client(new AnonymousAWSCredentials(), region);
        });

        services.TryAddSingleton<ISesRateLimiter, SesTokenBucketRateLimiter>();
        services.TryAddSingleton<IEmailDeliveryClient, SesV2EmailDeliveryClient>();
        services.AddScoped<IReleaseGateService, ReleaseGateService>();

        return services;
    }
}
