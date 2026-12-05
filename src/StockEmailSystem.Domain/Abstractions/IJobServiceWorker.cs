using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Domain.Abstractions;

public enum JobWorkerOutcomeKind
{
    Queued = 0,
    AwaitingWebhooks = 1,
    Skipped = 2,
    Failed = 3
}

public sealed record JobWorkerExecutionResult(
    Guid JobId,
    DateOnly EtDate,
    TriggerTimeSlot TimeSlot,
    Guid CorrelationId,
    JobWorkerOutcomeKind Outcome,
    int RenderedServiceCount = 0,
    int DegradedServiceCount = 0,
    string? Message = null);

/// <summary>
/// Stateless V3 worker entry point: 1 Job Service = 1 Job = 1 Email.
/// </summary>
public interface IJobServiceWorker
{
    Task<JobWorkerExecutionResult> ExecuteUserJobAsync(
        Guid jobId,
        DateOnly etDate,
        string timeSlot,
        Guid correlationId,
        bool releaseImmediately = false,
        CancellationToken cancellationToken = default);
}
