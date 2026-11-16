using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;

namespace StockEmailSystem.Domain.MarketData;

/// <summary>
/// Cached combination report keyed per (Service, CanonicalSortedSources, EtDate + 30-min ET TimeSlot, PromptHash).
/// </summary>
public sealed record ServiceCombinationReport(
    ServiceName Service,
    IReadOnlyList<string> CanonicalDataSources,
    DateOnly EtDate,
    TriggerTimeSlot TimeSlot,
    string PromptHash,
    ModularLlmReport Analysis,
    IReadOnlyList<DataSourceRawPayload> RawPayloads,
    DateTimeOffset GeneratedAtUtc);
