using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.Scheduler.Orchestration;

/// <summary>
/// Primary entry point for evaluating a user's job against Data Source Cache (1st path)
/// and dispatching cache misses to DataService (2nd path).
/// </summary>
public interface ISchedulerOrchestrator
{
    Task<Result<ScheduleExecutionResult>> TriggerUserJobAsync(
        UserJob userJob,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);
}
