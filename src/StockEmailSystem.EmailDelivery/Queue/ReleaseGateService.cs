using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.EmailDelivery.Configuration;
using StockEmailSystem.EmailDelivery.Delivery;
using StockEmailSystem.EmailFactory.Delivery;

namespace StockEmailSystem.EmailDelivery.Queue;

/// <summary>
/// Control-Plane Release Gate service coordinating rate-limited Amazon SES v2 dispatch from public.email_queue.
/// Enforces atomic QUEUED/RELEASE_REQUESTED -> SENDING claims and late-arrival grace windows.
/// </summary>
public sealed class ReleaseGateService : IReleaseGateService
{
    private readonly IEmailQueueRepository _emailQueueRepository;
    private readonly IUserJobRepository _userJobRepository;
    private readonly IEmailDeliveryClient _emailDeliveryClient;
    private readonly ISesRateLimiter _rateLimiter;
    private readonly EmailDeliveryOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReleaseGateService> _logger;
    private readonly IEmailFileWriter? _emailFileWriter;

    public ReleaseGateService(
        IEmailQueueRepository emailQueueRepository,
        IUserJobRepository userJobRepository,
        IEmailDeliveryClient emailDeliveryClient,
        ISesRateLimiter rateLimiter,
        IOptions<EmailDeliveryOptions> options,
        TimeProvider timeProvider,
        ILogger<ReleaseGateService> logger,
        IEmailFileWriter? emailFileWriter = null)
    {
        _emailQueueRepository = emailQueueRepository;
        _userJobRepository = userJobRepository;
        _emailDeliveryClient = emailDeliveryClient;
        _rateLimiter = rateLimiter;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
        _emailFileWriter = emailFileWriter;
    }

    public async Task<ReleaseGateBatchResult> ReleaseSlotAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default)
    {
        var releaseAtUtc = ComputeSlotReleaseUtc(etDate, timeSlot);
        var graceMinutes = Math.Max(1, _options.ReleaseGraceWindowMinutes);
        var releaseGraceUntilUtc = releaseAtUtc.AddMinutes(graceMinutes);

        var activeJobs = await _userJobRepository.GetEnabledJobsForSlotAsync(timeSlot, cancellationToken);
        var pendingQueued = await _emailQueueRepository.GetPendingReleaseJobsForSlotAsync(etDate, timeSlot, cancellationToken);
        var queuedByJobId = pendingQueued.ToDictionary(item => item.JobId);

        var sentCount = 0;
        var deferredCount = 0;
        var failedCount = 0;
        var skippedCount = 0;
        var processedJobIds = new HashSet<Guid>();

        _logger.LogInformation(
            "[Release Gate] Processing slot {EtDate} {Slot} ET: {ActiveJobCount} active job(s), {QueuedCount} pre-rendered queue item(s).",
            etDate.ToString("yyyy-MM-dd"),
            timeSlot.Value,
            activeJobs.Count,
            pendingQueued.Count);

        foreach (var job in activeJobs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            processedJobIds.Add(job.JobId);

            if (queuedByJobId.ContainsKey(job.JobId))
            {
                var outcome = await TryClaimAndSendAsync(job.JobId, etDate, timeSlot, cancellationToken);
                IncrementOutcomeCounter(outcome, ref sentCount, ref failedCount, ref skippedCount);
                continue;
            }

            var recipientEmail = job.User?.Email?.Trim();
            if (string.IsNullOrWhiteSpace(recipientEmail))
            {
                _logger.LogWarning(
                    "[Release Gate] Skipping JobId {JobId} for slot {EtDate} {Slot}: user has no recipient email.",
                    job.JobId,
                    etDate,
                    timeSlot.Value);
                skippedCount++;
                continue;
            }

            var placeholder = await _emailQueueRepository.UpsertReleaseRequestedAsync(
                job.JobId,
                job.Uuid,
                etDate,
                timeSlot,
                recipientEmail,
                releaseAtUtc,
                releaseGraceUntilUtc,
                cancellationToken);

            if (placeholder is not null)
            {
                deferredCount++;
                _logger.LogInformation(
                    "[Release Gate] Marked JobId {JobId} as RELEASE_REQUESTED (grace until {GraceUntil:O}).",
                    job.JobId,
                    releaseGraceUntilUtc);
                continue;
            }

            // Placeholder upsert returned null -> row already exists (could have just received MIME or already SENT).
            var raceOutcome = await TryClaimAndSendAsync(job.JobId, etDate, timeSlot, cancellationToken);
            IncrementOutcomeCounter(raceOutcome, ref sentCount, ref failedCount, ref skippedCount);
        }

        // Also release any remaining QUEUED items for this slot not covered in activeJobs (e.g., manual run triggers).
        foreach (var item in pendingQueued)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!processedJobIds.Add(item.JobId))
            {
                continue;
            }

            var outcome = await TryClaimAndSendAsync(item.JobId, etDate, timeSlot, cancellationToken);
            IncrementOutcomeCounter(outcome, ref sentCount, ref failedCount, ref skippedCount);
        }

        var result = new ReleaseGateBatchResult(
            EtDate: etDate,
            TimeSlot: timeSlot,
            SentCount: sentCount,
            DeferredReleaseRequestedCount: deferredCount,
            FailedCount: failedCount,
            SkippedAlreadyProcessedCount: skippedCount);

        _logger.LogInformation(
            "[Release Gate] Completed slot {EtDate} {Slot} ET: Sent={Sent}, Deferred={Deferred}, Failed={Failed}, Skipped={Skipped}.",
            etDate.ToString("yyyy-MM-dd"),
            timeSlot.Value,
            sentCount,
            deferredCount,
            failedCount,
            skippedCount);

        return result;
    }

    public async Task<bool> ReleaseSingleJobAsync(
        Guid jobId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default)
    {
        var outcome = await TryClaimAndSendAsync(jobId, etDate, timeSlot, cancellationToken);
        return outcome == SingleSendOutcome.Sent;
    }

    private async Task<SingleSendOutcome> TryClaimAndSendAsync(
        Guid jobId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken)
    {
        var claimed = await _emailQueueRepository.TryClaimForSendingAsync(jobId, etDate, timeSlot, cancellationToken);
        if (claimed is null || string.IsNullOrWhiteSpace(claimed.RawMime))
        {
            return SingleSendOutcome.Skipped;
        }

        try
        {
            using var lease = await _rateLimiter.AcquireAsync(1, cancellationToken);
            if (!lease.IsAcquired)
            {
                await _emailQueueRepository.MarkFailedAsync(
                    claimed.QueueId,
                    "SES rate limiter rejected permit acquisition.",
                    allowRetry: true,
                    CancellationToken.None);
                return SingleSendOutcome.Failed;
            }

            if (_options.SaveEmlCopy && _emailFileWriter is not null)
            {
                await _emailFileWriter.WriteRawMimeAsync(
                    claimed.RawMime,
                    claimed.QueueId,
                    _timeProvider.GetUtcNow(),
                    cancellationToken);
            }

            string sesMessageId;
            if (_options.EnableEmailDelivery)
            {
                sesMessageId = await _emailDeliveryClient.SendRawMimeAsync(
                    claimed.RawMime,
                    claimed.RecipientEmail,
                    claimed.QueueId,
                    cancellationToken);
            }
            else
            {
                sesMessageId = $"delivery-disabled-{claimed.QueueId:N}";
                _logger.LogInformation(
                    "[Release Gate] EnableEmailDelivery=false; skipping live SES send for QueueId {QueueId} (JobId {JobId}).",
                    claimed.QueueId,
                    claimed.JobId);
            }

            await _emailQueueRepository.MarkSentAsync(
                claimed.QueueId,
                sesMessageId,
                _timeProvider.GetUtcNow(),
                cancellationToken);

            return SingleSendOutcome.Sent;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await _emailQueueRepository.MarkFailedAsync(
                claimed.QueueId,
                "Delivery cancelled before completion.",
                allowRetry: true,
                CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            var allowRetry = claimed.RetryCount + 1 < Math.Max(1, _options.MaxDeliveryRetries);
            _logger.LogError(
                ex,
                "[Release Gate] Failed to send QueueId {QueueId} (JobId {JobId}, Attempt {Attempt}/{MaxAttempts}, AllowRetry={AllowRetry}).",
                claimed.QueueId,
                claimed.JobId,
                claimed.RetryCount + 1,
                _options.MaxDeliveryRetries,
                allowRetry);

            await _emailQueueRepository.MarkFailedAsync(
                claimed.QueueId,
                ex.Message,
                allowRetry,
                CancellationToken.None);

            return SingleSendOutcome.Failed;
        }
    }

    private static DateTimeOffset ComputeSlotReleaseUtc(DateOnly etDate, TriggerTimeSlot timeSlot)
    {
        var localDateTime = etDate.ToDateTime(timeSlot.Time, DateTimeKind.Unspecified);
        var easternZone = EasternTimeHelper.EasternTimeZone;
        if (easternZone.IsInvalidTime(localDateTime))
        {
            localDateTime = localDateTime.AddHours(1);
        }

        var offset = easternZone.GetUtcOffset(localDateTime);
        return new DateTimeOffset(localDateTime, offset).ToUniversalTime();
    }

    private static void IncrementOutcomeCounter(
        SingleSendOutcome outcome,
        ref int sentCount,
        ref int failedCount,
        ref int skippedCount)
    {
        switch (outcome)
        {
            case SingleSendOutcome.Sent:
                sentCount++;
                break;
            case SingleSendOutcome.Failed:
                failedCount++;
                break;
            default:
                skippedCount++;
                break;
        }
    }

    private enum SingleSendOutcome
    {
        Sent,
        Failed,
        Skipped
    }
}
