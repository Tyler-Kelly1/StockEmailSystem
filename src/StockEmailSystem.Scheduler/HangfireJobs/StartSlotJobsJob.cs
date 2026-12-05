using System.ComponentModel;
using Hangfire;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Scheduler.Configuration;

namespace StockEmailSystem.Scheduler.HangfireJobs;

/// <summary>
/// Control-Plane "Start Jobs" fan-out job running 15 minutes prior to each 30-minute ET slot (15,45 * * * * ET).
/// Scans enabled users_jobs and enqueues 1 stateless Hangfire task per job onto queue "job-workers".
/// </summary>
public interface IStartSlotJobsJob
{
    [Queue(JobQueueNames.ControlPlane)]
    [DisplayName("Start Upcoming 30-Min ET Slot Jobs")]
    Task<int> ExecuteUpcomingEasternSlotAsync(CancellationToken cancellationToken = default);

    [Queue(JobQueueNames.ControlPlane)]
    [DisplayName("Start User Jobs for ET Slot {0} (ReleaseImmediately={1})")]
    Task<int> ExecuteSlotAsync(
        string rawTimeSlot,
        bool releaseImmediately = false,
        CancellationToken cancellationToken = default);
}

public sealed class StartSlotJobsJob : IStartSlotJobsJob
{
    public const string RecurringJobId = "start-et-30min-jobs";

    private readonly IUserJobRepository _userJobRepository;
    private readonly IJobEnqueuer _jobEnqueuer;
    private readonly SchedulerOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StartSlotJobsJob> _logger;

    public StartSlotJobsJob(
        IUserJobRepository userJobRepository,
        IJobEnqueuer jobEnqueuer,
        IOptions<SchedulerOptions> options,
        TimeProvider timeProvider,
        ILogger<StartSlotJobsJob> logger)
    {
        _userJobRepository = userJobRepository;
        _jobEnqueuer = jobEnqueuer;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    [Queue(JobQueueNames.ControlPlane)]
    [AutomaticRetry(Attempts = 0)]
    [DisplayName("Start Upcoming 30-Min ET Slot Jobs")]
    public async Task<int> ExecuteUpcomingEasternSlotAsync(CancellationToken cancellationToken = default)
    {
        var leadMinutes = Math.Clamp(_options.PrepareLeadMinutes, 0, 60);
        var (etDate, upcomingSlot) = ResolveUpcomingEasternSlot(_timeProvider.GetUtcNow(), leadMinutes);
        return await FanOutSlotAsync(etDate, upcomingSlot, releaseImmediately: false, cancellationToken);
    }

    [Queue(JobQueueNames.ControlPlane)]
    [AutomaticRetry(Attempts = 0)]
    [DisplayName("Start User Jobs for ET Slot {0} (ReleaseImmediately={1})")]
    public async Task<int> ExecuteSlotAsync(
        string rawTimeSlot,
        bool releaseImmediately = false,
        CancellationToken cancellationToken = default)
    {
        var slotResult = TriggerTimeSlot.Create(rawTimeSlot);
        if (slotResult.IsFailure)
        {
            throw new ArgumentException(slotResult.Error, nameof(rawTimeSlot));
        }

        var (etDate, _) = TriggerTimeSlot.FromUtcTimestamp(_timeProvider.GetUtcNow());
        return await FanOutSlotAsync(etDate, slotResult.Value, releaseImmediately, cancellationToken);
    }

    public static (DateOnly EtDate, TriggerTimeSlot Slot) ResolveUpcomingEasternSlot(
        DateTimeOffset nowUtc,
        int prepareLeadMinutes)
    {
        // Add lead time, then round to the nearest 30-minute boundary (+15 min before floor)
        // so minor cron jitter (e.g. 07:44:59 + 15m = 07:59:59) cleanly snaps to 08:00 ET.
        var targetWithRounding = nowUtc.AddMinutes(prepareLeadMinutes + 15);
        return TriggerTimeSlot.FromUtcTimestamp(targetWithRounding);
    }

    private async Task<int> FanOutSlotAsync(
        DateOnly etDate,
        TriggerTimeSlot slot,
        bool releaseImmediately,
        CancellationToken cancellationToken)
    {
        var jobs = await _userJobRepository.GetEnabledJobsForSlotAsync(slot, cancellationToken);

        _logger.LogInformation(
            "[StartSlotJobs] Loaded {JobCount} enabled user job(s) for {EtDate} {Slot} ET (ReleaseImmediately={ReleaseImmediately}).",
            jobs.Count,
            etDate.ToString("yyyy-MM-dd"),
            slot.Value,
            releaseImmediately);

        var enqueuedCount = 0;
        foreach (var job in jobs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var correlationId = Guid.NewGuid();
            var hangfireJobId = _jobEnqueuer.EnqueueUserJob(
                job.JobId,
                etDate,
                slot.Value,
                correlationId,
                releaseImmediately);

            enqueuedCount++;
            _logger.LogDebug(
                "[StartSlotJobs] Enqueued JobId {JobId} -> HangfireJobId {HangfireJobId} on queue '{Queue}' (CorrelationId={CorrelationId}).",
                job.JobId,
                hangfireJobId,
                JobQueueNames.JobWorkers,
                correlationId);
        }

        return enqueuedCount;
    }
}
