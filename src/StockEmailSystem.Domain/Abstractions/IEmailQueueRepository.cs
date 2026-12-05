using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Domain.Abstractions;

public sealed record EmailQueueUpsertResult(
    EmailQueueItem Item,
    bool ShouldReleaseImmediately);

public sealed record EmailHistorySummary(
    int TotalSent,
    DateTimeOffset? LastSentAtUtc);

public sealed record EmailHistoryPage(
    IReadOnlyList<EmailQueueItem> Items,
    EmailHistorySummary Summary);

/// <summary>
/// Durable PostgreSQL repository for public.email_queue supporting idempotent upserts,
/// atomic QUEUED/RELEASE_REQUESTED -> SENDING claims, late-arrival grace windows, and MIME cleanup.
/// </summary>
public interface IEmailQueueRepository
{
    Task<EmailQueueUpsertResult> UpsertQueuedAsync(
        EmailQueueItem item,
        bool releaseImmediatelyRequested = false,
        CancellationToken cancellationToken = default);

    Task<EmailQueueItem?> UpsertReleaseRequestedAsync(
        Guid jobId,
        Guid userUuid,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string recipientEmail,
        DateTimeOffset releaseAtUtc,
        DateTimeOffset releaseGraceUntilUtc,
        CancellationToken cancellationToken = default);

    Task<EmailQueueItem?> TryClaimForSendingAsync(
        Guid jobId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);

    Task MarkSentAsync(
        Guid queueId,
        string sesMessageId,
        DateTimeOffset sentAtUtc,
        CancellationToken cancellationToken = default);

    Task MarkFailedAsync(
        Guid queueId,
        string errorMessage,
        bool allowRetry = false,
        CancellationToken cancellationToken = default);

    Task<int> CancelUnsentForJobAsync(
        Guid jobId,
        DateOnly? etDate = null,
        CancellationToken cancellationToken = default);

    Task<int> StripExpiredSentMimeBodiesAsync(
        DateTimeOffset sentBeforeUtc,
        int batchSize = 1000,
        CancellationToken cancellationToken = default);

    Task<int> MarkExpiredGraceWindowsAsMissedAsync(
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EmailQueueItem>> GetPendingReleaseJobsForSlotAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);

    Task<EmailHistoryPage> GetUserHistoryAsync(
        Guid userUuid,
        int limit = 50,
        CancellationToken cancellationToken = default);
}
