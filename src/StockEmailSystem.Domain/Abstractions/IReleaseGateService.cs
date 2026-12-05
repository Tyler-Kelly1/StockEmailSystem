using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Domain.Abstractions;

public sealed record ReleaseGateBatchResult(
    DateOnly EtDate,
    TriggerTimeSlot TimeSlot,
    int SentCount,
    int DeferredReleaseRequestedCount,
    int FailedCount,
    int SkippedAlreadyProcessedCount);

/// <summary>
/// Control-Plane EmailQueue .NET + Release Gate service responsible for rate-limited SES dispatch.
/// </summary>
public interface IReleaseGateService
{
    Task<ReleaseGateBatchResult> ReleaseSlotAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);

    Task<bool> ReleaseSingleJobAsync(
        Guid jobId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);
}
