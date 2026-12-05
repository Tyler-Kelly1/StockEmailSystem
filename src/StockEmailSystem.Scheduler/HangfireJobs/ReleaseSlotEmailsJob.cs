using System.ComponentModel;
using System.Globalization;
using Hangfire;
using Microsoft.Extensions.Logging;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Scheduler.HangfireJobs;

/// <summary>
/// Control-Plane "Release Job(s) by ID" job running on the exact 30-minute ET boundary (0,30 * * * * ET),
/// plus single-job release support for late-arrival grace windows and manual Run-Now triggers.
/// </summary>
public interface IReleaseSlotEmailsJob
{
    [Queue(JobQueueNames.ControlPlane)]
    [DisplayName("Release Queued Emails for Current 30-Min ET Slot")]
    Task<ReleaseGateBatchResult> ReleaseCurrentEasternSlotAsync(CancellationToken cancellationToken = default);

    [Queue(JobQueueNames.ControlPlane)]
    [DisplayName("Release Queued Emails for ET Slot {0}")]
    Task<ReleaseGateBatchResult> ReleaseSlotAsync(string rawTimeSlot, CancellationToken cancellationToken = default);

    [Queue(JobQueueNames.ControlPlane)]
    [DisplayName("Release Single Queued Email for Job {0} ({1} {2} ET)")]
    Task<bool> ReleaseSingleJobAsync(
        Guid jobId,
        string etDateIso,
        string timeSlot,
        CancellationToken cancellationToken = default);
}

public sealed class ReleaseSlotEmailsJob : IReleaseSlotEmailsJob
{
    public const string RecurringJobId = "release-et-30min-emails";

    private readonly IReleaseGateService _releaseGateService;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReleaseSlotEmailsJob> _logger;

    public ReleaseSlotEmailsJob(
        IReleaseGateService releaseGateService,
        TimeProvider timeProvider,
        ILogger<ReleaseSlotEmailsJob> logger)
    {
        _releaseGateService = releaseGateService;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    [Queue(JobQueueNames.ControlPlane)]
    [AutomaticRetry(Attempts = 0)]
    [DisplayName("Release Queued Emails for Current 30-Min ET Slot")]
    public async Task<ReleaseGateBatchResult> ReleaseCurrentEasternSlotAsync(CancellationToken cancellationToken = default)
    {
        // Round to nearest 30-min boundary (+15 min before floor) so 07:59:59 ET snaps to 08:00 ET.
        var (etDate, slot) = TriggerTimeSlot.FromUtcTimestamp(_timeProvider.GetUtcNow().AddMinutes(15));
        _logger.LogInformation(
            "[ReleaseSlotEmailsJob] Triggering Release Gate for ET slot {EtDate} {Slot}.",
            etDate.ToString("yyyy-MM-dd"),
            slot.Value);

        return await _releaseGateService.ReleaseSlotAsync(etDate, slot, cancellationToken);
    }

    [Queue(JobQueueNames.ControlPlane)]
    [AutomaticRetry(Attempts = 0)]
    [DisplayName("Release Queued Emails for ET Slot {0}")]
    public async Task<ReleaseGateBatchResult> ReleaseSlotAsync(
        string rawTimeSlot,
        CancellationToken cancellationToken = default)
    {
        var slotResult = TriggerTimeSlot.Create(rawTimeSlot);
        if (slotResult.IsFailure)
        {
            throw new ArgumentException(slotResult.Error, nameof(rawTimeSlot));
        }

        var (etDate, _) = TriggerTimeSlot.FromUtcTimestamp(_timeProvider.GetUtcNow());
        return await _releaseGateService.ReleaseSlotAsync(etDate, slotResult.Value, cancellationToken);
    }

    [Queue(JobQueueNames.ControlPlane)]
    [AutomaticRetry(Attempts = 2)]
    [DisplayName("Release Single Queued Email for Job {0} ({1} {2} ET)")]
    public async Task<bool> ReleaseSingleJobAsync(
        Guid jobId,
        string etDateIso,
        string timeSlot,
        CancellationToken cancellationToken = default)
    {
        if (!DateOnly.TryParseExact(etDateIso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var etDate))
        {
            throw new ArgumentException($"Invalid ISO date '{etDateIso}'. Expected yyyy-MM-dd.", nameof(etDateIso));
        }

        var slotResult = TriggerTimeSlot.Create(timeSlot);
        if (slotResult.IsFailure)
        {
            throw new ArgumentException(slotResult.Error, nameof(timeSlot));
        }

        return await _releaseGateService.ReleaseSingleJobAsync(jobId, etDate, slotResult.Value, cancellationToken);
    }
}
