using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Domain.Abstractions;

public sealed record ReadyWebhookJobResume(
    Guid JobId,
    DateOnly EtDate,
    string TimeSlot,
    Guid CorrelationId,
    bool ReleaseImmediately);

/// <summary>
/// Durable PostgreSQL store for asynchronous webhook runs and job waiters.
/// Supports multi-webhook fan-in so a job resumes only when ALL runs it is waiting on reach a terminal state.
/// </summary>
public interface IWebhookRunStore
{
    Task<InFlightWebhookRun> RegisterRunAsync(
        InFlightWebhookRun run,
        CancellationToken cancellationToken = default);

    Task<InFlightWebhookRun?> GetByRunIdAsync(
        string runId,
        CancellationToken cancellationToken = default);

    Task<InFlightWebhookRun?> FindActiveRunForServiceAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);

    Task AttachWaiterAsync(
        WebhookJobWaiter waiter,
        CancellationToken cancellationToken = default);

    Task<bool> MarkRunCompletedAsync(
        string runId,
        CancellationToken cancellationToken = default);

    Task<bool> MarkRunFailedAsync(
        string runId,
        string errorMessage,
        CancellationToken cancellationToken = default);

    Task<bool> MarkRunTimedOutAsync(
        string runId,
        string errorMessage,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReadyWebhookJobResume>> GetReadyJobsToResumeForRunAsync(
        string runId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InFlightWebhookRun>> GetOverdueRunsAsync(
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InFlightWebhookRun>> GetPendingRunsAsync(
        CancellationToken cancellationToken = default);
}
