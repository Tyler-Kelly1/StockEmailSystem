using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Domain.Schedules;

/// <summary>
/// Canonical service + sorted data source combination requested for a user job.
/// </summary>
public sealed record ServiceSourceSelection(
    ServiceName Service,
    IReadOnlyList<string> CanonicalDataSources)
{
    public string CanonicalSourcesKey => string.Join(",", CanonicalDataSources);

    public static ServiceSourceSelection Create(ServiceName service, IEnumerable<string> dataSources)
    {
        var canonical = dataSources
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => DataSourceIds.NormalizeCanonical(s) ?? s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ServiceSourceSelection(service, canonical);
    }
}

/// <summary>
/// Represents the outcome of the Scheduler evaluating a user's job selections
/// across Path 1st (Data Source Cache Hit -> DataBuilder) and Path 2nd (Cache Miss -> DataService).
/// </summary>
public sealed record ScheduleExecutionResult(
    Guid CorrelationId,
    Guid UserUuid,
    Guid JobId,
    DateTimeOffset TriggeredAtUtc,
    DateOnly EtDate,
    TriggerTimeSlot TimeSlot,
    IReadOnlyList<ServiceSourceSelection> RequestedSelections,
    IReadOnlyList<ServiceSourceSelection> FirstPathCachedSelections,
    IReadOnlyList<ServiceSourceSelection> SecondPathDispatchedSelections,
    string? RecipientUserName = null,
    string? RecipientEmail = null);
