using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.Domain.Abstractions;

/// <summary>
/// Abstraction for dispatching Path 2nd (cache-miss) service+source combinations to DataService.
/// </summary>
public interface IDataServiceOrchestrator
{
    Task EnqueueMissingRequestsAsync(
        Guid correlationId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> missingSelections,
        CancellationToken cancellationToken = default);
}
