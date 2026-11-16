using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.Domain.Abstractions;

/// <summary>
/// Abstraction for DataBuilder orchestration across Path 1st (Data Source Cache hits)
/// and Path 2nd (signaled completion once DataService writes combination reports to Data Source Cache).
/// </summary>
public interface IDataBuilderOrchestrator
{
    Task InitializeScheduleAsync(
        ScheduleExecutionResult executionResult,
        CancellationToken cancellationToken = default);

    Task NotifySecondPathReadyAsync(
        Guid correlationId,
        IReadOnlyList<ServiceSourceSelection> readySelections,
        CancellationToken cancellationToken = default);

    Task FailScheduleAsync(
        Guid correlationId,
        string reason,
        CancellationToken cancellationToken = default);
}
