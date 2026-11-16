using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.DataBuilder.Aggregation;

public enum DigestExecutionStatus
{
    AwaitingSecondPath,
    Completed,
    Failed
}

/// <summary>
/// Thread-safe store tracking pending and completed multi-path modular digest aggregations by CorrelationId.
/// </summary>
public interface IDigestExecutionStore
{
    void RegisterSchedule(ScheduleExecutionResult executionResult);

    bool TryGetScheduleWindow(Guid correlationId, out DateOnly etDate, out TriggerTimeSlot timeSlot);

    DigestMergeOutcome MergeReportsAndTryComplete(
        Guid correlationId,
        IReadOnlyList<ServiceCombinationReport> incomingReports,
        DateTimeOffset nowUtc);

    bool MarkFailed(Guid correlationId, string reason);

    DigestExecutionSnapshot? GetSnapshot(Guid correlationId);

    IReadOnlyList<DigestExecutionSnapshot> GetAllSnapshots();
}

public sealed record DigestMergeOutcome(
    bool Found,
    bool ShouldDispatchDigest,
    DigestEmailPayload? DigestPayload,
    int ResolvedCount,
    int TotalExpectedCount,
    IReadOnlyList<string> RemainingSecondPathServices);

public sealed record DigestExecutionSnapshot(
    Guid CorrelationId,
    Guid UserUuid,
    Guid JobId,
    DateTimeOffset TriggeredAtUtc,
    DateOnly EtDate,
    string TimeSlot,
    DigestExecutionStatus Status,
    IReadOnlyList<string> RequestedServices,
    IReadOnlyList<string> FirstPathCachedServices,
    IReadOnlyList<string> SecondPathDispatchedServices,
    IReadOnlyList<string> PendingSecondPathServices,
    DigestEmailPayload? CompletedDigest,
    string? FailureReason = null,
    string? RecipientUserName = null,
    string? RecipientEmail = null);
