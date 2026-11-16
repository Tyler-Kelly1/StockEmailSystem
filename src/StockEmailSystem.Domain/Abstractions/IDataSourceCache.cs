using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.Domain.Abstractions;

/// <summary>
/// Abstraction for the two-layer Data Source Cache (in-memory for V2; Redis in future pre-production):
/// 1. Raw per-source payloads keyed per (dataSource, service, ET date + 30-min slot)
/// 2. Combination LLM reports keyed per (service, canonical sorted [sources], ET date + 30-min slot, promptHash)
/// </summary>
public interface IDataSourceCache
{
    Task<DataSourceCachePartitionResult> PartitionServiceRequestsAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> selections,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServiceCombinationReport>> GetCombinationReportsAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> selections,
        CancellationToken cancellationToken = default);

    Task SetCombinationReportAsync(
        ServiceCombinationReport report,
        TimeSpan ttl,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> GetRawPayloadsAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string dataSourceId,
        IReadOnlyList<ServiceName> services,
        CancellationToken cancellationToken = default);

    Task SetRawPayloadsAsync(
        IReadOnlyList<DataSourceRawPayload> payloads,
        TimeSpan ttl,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Provides the active prompt hash for a given combination of data sources so prompt edits invalidate cached LLM reports.
/// </summary>
public interface IPromptVersionProvider
{
    string ComputeCombinationPromptHash(IReadOnlyList<string> canonicalDataSources);
}

public sealed record DataSourceCachePartitionResult(
    IReadOnlyList<ServiceSourceSelection> CachedSelections,
    IReadOnlyList<ServiceSourceSelection> MissingSelections);
