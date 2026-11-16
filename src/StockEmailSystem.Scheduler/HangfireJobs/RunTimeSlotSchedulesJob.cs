using System.ComponentModel;
using Hangfire;
using Microsoft.Extensions.Logging;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Scheduler.Orchestration;

namespace StockEmailSystem.Scheduler.HangfireJobs;

/// <summary>
/// Hangfire dispatcher job that scans PostgreSQL "users_jobs" for jobs matching a 24-hour ET 30-minute slot
/// and triggers SchedulerOrchestrator for each matching user job.
/// </summary>
public interface IRunTimeSlotSchedulesJob
{
    [DisplayName("Scan & Run Current 30-Min ET Slot")]
    Task ExecuteCurrentEasternSlotAsync(CancellationToken cancellationToken = default);

    [DisplayName("Run User Jobs for ET Slot {0}")]
    Task ExecuteSlotAsync(string rawTimeSlot, CancellationToken cancellationToken = default);
}

public sealed class RunTimeSlotSchedulesJob : IRunTimeSlotSchedulesJob
{
    public const string RecurringDispatcherJobId = "scan-et-30min-schedules";
    public const string ManualCurrentSlotJobId = "run-current-et-slot";

    private readonly IUserJobRepository _userJobRepository;
    private readonly ISchedulerOrchestrator _schedulerOrchestrator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RunTimeSlotSchedulesJob> _logger;

    public RunTimeSlotSchedulesJob(
        IUserJobRepository userJobRepository,
        ISchedulerOrchestrator schedulerOrchestrator,
        TimeProvider timeProvider,
        ILogger<RunTimeSlotSchedulesJob> logger)
    {
        _userJobRepository = userJobRepository;
        _schedulerOrchestrator = schedulerOrchestrator;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0)]
    [DisplayName("Scan & Run Current 30-Min ET Slot")]
    public async Task ExecuteCurrentEasternSlotAsync(CancellationToken cancellationToken = default)
    {
        var (etDate, slot) = TriggerTimeSlot.FromUtcTimestamp(_timeProvider.GetUtcNow());
        await ExecuteSlotInternalAsync(etDate, slot, cancellationToken);
    }

    [AutomaticRetry(Attempts = 0)]
    [DisplayName("Run User Jobs for ET Slot {0}")]
    public async Task ExecuteSlotAsync(string rawTimeSlot, CancellationToken cancellationToken = default)
    {
        var slotResult = TriggerTimeSlot.Create(rawTimeSlot);
        if (slotResult.IsFailure)
        {
            throw new ArgumentException(slotResult.Error, nameof(rawTimeSlot));
        }

        var (etDate, _) = TriggerTimeSlot.FromUtcTimestamp(_timeProvider.GetUtcNow());
        await ExecuteSlotInternalAsync(etDate, slotResult.Value, cancellationToken);
    }

    private async Task ExecuteSlotInternalAsync(
        DateOnly etDate,
        TriggerTimeSlot slot,
        CancellationToken cancellationToken)
    {
        var jobs = await _userJobRepository.GetJobsWithSelectionsForSlotAsync(slot, cancellationToken);

        _logger.LogInformation(
            "[Hangfire ET Slot {Date} {Slot}] Loaded {JobCount} matching job(s) from PostgreSQL users_jobs.",
            etDate.ToString("yyyy-MM-dd"),
            slot.Value,
            jobs.Count);

        if (jobs.Count == 0)
        {
            return;
        }

        foreach (var job in jobs)
        {
            var result = await _schedulerOrchestrator.TriggerUserJobAsync(
                job,
                etDate,
                slot,
                cancellationToken);

            if (result.IsFailure)
            {
                _logger.LogError(
                    "[Hangfire ET Slot {Slot}] Rejected JobId {JobId} (User: {UserName}): {Error}",
                    slot.Value,
                    job.JobId,
                    job.User?.UserName ?? job.Uuid.ToString("D"),
                    result.Error);
                continue;
            }

            _logger.LogInformation(
                "[Hangfire ET Slot {Slot}] Dispatched JobId {JobId} -> CorrelationId: {CorrelationId} | Path 1st Hits: {Hits} | Path 2nd Misses: {Misses}",
                slot.Value,
                job.JobId,
                result.Value.CorrelationId,
                result.Value.FirstPathCachedSelections.Count,
                result.Value.SecondPathDispatchedSelections.Count);
        }
    }
}
