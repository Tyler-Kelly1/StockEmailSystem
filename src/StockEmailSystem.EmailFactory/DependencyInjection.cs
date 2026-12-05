using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockEmailSystem.EmailFactory.Configuration;
using StockEmailSystem.EmailFactory.Delivery;
using StockEmailSystem.EmailFactory.Rendering;

namespace StockEmailSystem.EmailFactory;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the pure stateless EmailFactory MimeKit rendering module (zero AWS SES SDK or credentials).
    /// Safe for registration inside stateless JobWorker containers.
    /// </summary>
    public static IServiceCollection AddEmailFactoryRenderingModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<EmailFactoryOptions>()
            .Bind(configuration.GetSection(EmailFactoryOptions.SectionName));

        services.TryAddSingleton<IMimeDigestBuilder, MimeDigestBuilder>();
        services.TryAddSingleton<IEmailFileWriter, FileSystemEmailWriter>();

        return services;
    }

    /// <summary>
    /// Alias for <see cref="AddEmailFactoryRenderingModule"/> preserving module registration naming.
    /// </summary>
    public static IServiceCollection AddEmailFactoryModule(
        this IServiceCollection services,
        IConfiguration configuration) =>
        services.AddEmailFactoryRenderingModule(configuration);
}
