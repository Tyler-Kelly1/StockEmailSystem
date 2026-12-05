namespace StockEmailSystem.Scheduler.HangfireJobs;

/// <summary>
/// Canonical Hangfire queue names separating Control-Plane orchestration from stateless JobWorker execution.
/// </summary>
public static class JobQueueNames
{
    public const string ControlPlane = "control-plane";
    public const string JobWorkers = "job-workers";
}
