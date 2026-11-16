using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockEmailSystem.Scheduler.HangfireJobs;
using StockEmailSystem.Scheduler.Orchestration;

namespace StockEmailSystem.Scheduler;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the V2 Scheduler module services and Hangfire ET slot jobs via DI.
    /// </summary>
    public static IServiceCollection AddSchedulerModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<ISchedulerOrchestrator, SchedulerOrchestrator>();
        services.AddScoped<IRunTimeSlotSchedulesJob, RunTimeSlotSchedulesJob>();

        return services;
    }
}
