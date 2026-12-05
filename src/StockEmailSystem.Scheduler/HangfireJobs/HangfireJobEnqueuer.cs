using System.Globalization;
using Hangfire;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.Domain.Abstractions;

namespace StockEmailSystem.Scheduler.HangfireJobs;

/// <summary>
/// Hangfire-backed <see cref="IJobEnqueuer"/> routing worker tasks to "job-workers"
/// and single-job release tasks to "control-plane".
/// </summary>
public sealed class HangfireJobEnqueuer : IJobEnqueuer
{
    private readonly IBackgroundJobClient _backgroundJobClient;

    public HangfireJobEnqueuer(IBackgroundJobClient backgroundJobClient)
    {
        _backgroundJobClient = backgroundJobClient;
    }

    public string EnqueueUserJob(
        Guid jobId,
        DateOnly etDate,
        string timeSlot,
        Guid correlationId,
        bool releaseImmediately = false) =>
        _backgroundJobClient.Enqueue<IJobServiceWorker>(
            JobQueueNames.JobWorkers,
            worker => worker.ExecuteUserJobAsync(jobId, etDate, timeSlot, correlationId, releaseImmediately, CancellationToken.None));

    public string EnqueueReleaseSingleJob(
        Guid jobId,
        DateOnly etDate,
        string timeSlot)
    {
        var etDateIso = etDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return _backgroundJobClient.Enqueue<IReleaseSlotEmailsJob>(
            JobQueueNames.ControlPlane,
            job => job.ReleaseSingleJobAsync(jobId, etDateIso, timeSlot, CancellationToken.None));
    }
}
