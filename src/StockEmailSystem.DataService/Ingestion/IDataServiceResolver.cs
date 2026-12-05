using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.DataService.Ingestion;

public enum DataServiceResolveOutcomeKind
{
    Resolved = 0,
    AwaitingWebhooks = 1,
    AllSourcesFailed = 2
}

public sealed record DataServiceResolveResult(
    DataServiceResolveOutcomeKind Outcome,
    ServiceCombinationReport? Report = null,
    bool IsDegraded = false,
    IReadOnlyList<string>? DegradedSources = null,
    TimeSpan? RecommendedTtl = null,
    IReadOnlyList<string>? PendingWebhookRunIds = null,
    string? ErrorMessage = null)
{
    public static DataServiceResolveResult Resolved(
        ServiceCombinationReport report,
        bool isDegraded,
        IReadOnlyList<string> degradedSources,
        TimeSpan recommendedTtl) =>
        new(
            DataServiceResolveOutcomeKind.Resolved,
            Report: report,
            IsDegraded: isDegraded,
            DegradedSources: degradedSources,
            RecommendedTtl: recommendedTtl);

    public static DataServiceResolveResult AwaitingWebhooks(IReadOnlyList<string> pendingRunIds) =>
        new(
            DataServiceResolveOutcomeKind.AwaitingWebhooks,
            PendingWebhookRunIds: pendingRunIds);

    public static DataServiceResolveResult AllSourcesFailed(
        IReadOnlyList<string> failedSources,
        string? errorMessage = null) =>
        new(
            DataServiceResolveOutcomeKind.AllSourcesFailed,
            DegradedSources: failedSources,
            ErrorMessage: errorMessage ?? $"All selected data sources failed: {string.Join(", ", failedSources)}.");
}

/// <summary>
/// Stateless V3 resolver owned by DataService. Resolves a single ServiceSourceSelection using
/// PostgreSQL PG LOCK GATE on raw_data_cache, durable webhook runs, hard-typed IDataSourceClients,
/// and DeepSeek full-context synthesis with graceful degradation.
/// </summary>
public interface IDataServiceResolver
{
    Task<DataServiceResolveResult> ResolveSelectionAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        Guid correlationId,
        string promptHash,
        string ownerWorkerId,
        CancellationToken cancellationToken = default);
}
