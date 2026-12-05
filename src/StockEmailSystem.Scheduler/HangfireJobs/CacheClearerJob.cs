using System.ComponentModel;
using Hangfire;
using StockEmailSystem.Domain.Abstractions;

namespace StockEmailSystem.Scheduler.HangfireJobs;

/// <summary>
/// Recurring Hangfire job (every 10 minutes UTC) driving Cache Control .NET cleanup.
/// </summary>
public interface ICacheClearerJob
{
    [Queue(JobQueueNames.ControlPlane)]
    [DisplayName("Cache Control .NET — Cleanup Expired Cache & Old MIME")]
    Task<CacheControlCleanupSummary> ExecuteAsync(CancellationToken cancellationToken = default);
}

public sealed class CacheClearerJob : ICacheClearerJob
{
    public const string RecurringJobId = "cache-control-cleanup";

    private readonly ICacheControlService _cacheControlService;

    public CacheClearerJob(ICacheControlService cacheControlService)
    {
        _cacheControlService = cacheControlService;
    }

    [Queue(JobQueueNames.ControlPlane)]
    [AutomaticRetry(Attempts = 0)]
    [DisplayName("Cache Control .NET — Cleanup Expired Cache & Old MIME")]
    public Task<CacheControlCleanupSummary> ExecuteAsync(CancellationToken cancellationToken = default) =>
        _cacheControlService.RunCleanupCycleAsync(cancellationToken);
}
