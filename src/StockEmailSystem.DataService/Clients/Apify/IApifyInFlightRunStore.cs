using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.DataService.Clients.Apify;

/// <summary>
/// Tracks in-flight Path 2nd ingestion runs awaiting completion via the Apify Webhook callback.
/// </summary>
public interface IApifyInFlightRunStore
{
    void RegisterPendingRun(
        string runId,
        Guid correlationId,
        string defaultDatasetId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> pendingSelections,
        IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> cachedRawBySource,
        Task<IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>> syncFetchTask);

    bool TryTakePendingRun(
        ApifyWebhookPayload payload,
        Guid? queryCorrelationId,
        out InFlightIngestionRun? pendingRun);

    IReadOnlyList<PendingApifyRunInfo> GetPendingRuns();
}

public sealed record InFlightIngestionRun(
    string RunId,
    Guid CorrelationId,
    string DefaultDatasetId,
    DateOnly EtDate,
    TriggerTimeSlot TimeSlot,
    IReadOnlyList<ServiceSourceSelection> PendingSelections,
    IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> CachedRawBySource,
    Task<IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>> SyncFetchTask,
    DateTimeOffset RegisteredAtUtc);

public sealed record PendingApifyRunInfo(
    string RunId,
    Guid CorrelationId,
    string DefaultDatasetId,
    IReadOnlyList<string> Services,
    DateTimeOffset RegisteredAtUtc);
