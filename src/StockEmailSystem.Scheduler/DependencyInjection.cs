using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Scheduler.Configuration;
using StockEmailSystem.Scheduler.HangfireJobs;
using StockEmailSystem.Scheduler.Services;

namespace StockEmailSystem.Scheduler;

public static class DependencyInjection
{
    /// <summary>
    /// Registers ONLY the Hangfire queue enqueuer (safe for stateless JobWorker hosts).
    /// </summary>
    public static IServiceCollection AddHangfireJobEnqueuer(this IServiceCollection services)
    {
        services.AddScoped<IJobEnqueuer, HangfireJobEnqueuer>();
        return services;
    }

    /// <summary>
    /// Registers the Control-Plane Scheduler and Cache Control .NET module.
    /// </summary>
    public static IServiceCollection AddSchedulerModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.Configure<SchedulerOptions>(configuration.GetSection(SchedulerOptions.SectionName));

        services.AddHangfireJobEnqueuer();
        services.AddScoped<ICacheControlService, CacheControlService>();
        services.AddScoped<IStartSlotJobsJob, StartSlotJobsJob>();
        services.AddScoped<IReleaseSlotEmailsJob, ReleaseSlotEmailsJob>();
        services.AddScoped<ICacheClearerJob, CacheClearerJob>();
        services.AddScoped<IWebhookTimeoutReaperJob, WebhookTimeoutReaperJob>();

        return services;
    }
}
