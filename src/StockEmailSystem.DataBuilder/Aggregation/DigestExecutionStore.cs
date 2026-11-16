using System.Collections.Concurrent;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.DataBuilder.Aggregation;

public sealed class DigestExecutionStore : IDigestExecutionStore
{
    private readonly ConcurrentDictionary<Guid, ExecutionEntry> _entries = new();

    public void RegisterSchedule(ScheduleExecutionResult executionResult)
    {
        _entries.TryAdd(executionResult.CorrelationId, new ExecutionEntry(executionResult));
    }

    public bool TryGetScheduleWindow(Guid correlationId, out DateOnly etDate, out TriggerTimeSlot timeSlot)
    {
        if (_entries.TryGetValue(correlationId, out var entry))
        {
            etDate = entry.Schedule.EtDate;
            timeSlot = entry.Schedule.TimeSlot;
            return true;
        }

        etDate = default;
        timeSlot = default;
        return false;
    }

    public DigestMergeOutcome MergeReportsAndTryComplete(
        Guid correlationId,
        IReadOnlyList<ServiceCombinationReport> incomingReports,
        DateTimeOffset nowUtc)
    {
        if (!_entries.TryGetValue(correlationId, out var entry))
        {
            return new DigestMergeOutcome(
                Found: false,
                ShouldDispatchDigest: false,
                DigestPayload: null,
                ResolvedCount: 0,
                TotalExpectedCount: 0,
                RemainingSecondPathServices: []);
        }

        lock (entry.SyncRoot)
        {
            foreach (var report in incomingReports)
            {
                var key = BuildSelectionKey(report.Service, report.CanonicalDataSources);
                entry.ResolvedReports[key] = report;
            }

            var remainingSecondPath = entry.Schedule.SecondPathDispatchedSelections
                .Where(s => !entry.ResolvedReports.ContainsKey(BuildSelectionKey(s.Service, s.CanonicalDataSources)))
                .Select(FormatSelectionLabel)
                .ToList();

            var allRequestedResolved = entry.Schedule.RequestedSelections
                .All(s => entry.ResolvedReports.ContainsKey(BuildSelectionKey(s.Service, s.CanonicalDataSources)));

            if (!entry.Dispatched && allRequestedResolved && remainingSecondPath.Count == 0)
            {
                entry.Dispatched = true;
                entry.Status = DigestExecutionStatus.Completed;
                entry.CompletedDigest = BuildPayload(entry.Schedule, entry.ResolvedReports, nowUtc);

                return new DigestMergeOutcome(
                    Found: true,
                    ShouldDispatchDigest: true,
                    DigestPayload: entry.CompletedDigest,
                    ResolvedCount: entry.ResolvedReports.Count,
                    TotalExpectedCount: entry.Schedule.RequestedSelections.Count,
                    RemainingSecondPathServices: remainingSecondPath);
            }

            return new DigestMergeOutcome(
                Found: true,
                ShouldDispatchDigest: false,
                DigestPayload: entry.CompletedDigest,
                ResolvedCount: entry.ResolvedReports.Count,
                TotalExpectedCount: entry.Schedule.RequestedSelections.Count,
                RemainingSecondPathServices: remainingSecondPath);
        }
    }

    public bool MarkFailed(Guid correlationId, string reason)
    {
        if (!_entries.TryGetValue(correlationId, out var entry))
        {
            return false;
        }

        lock (entry.SyncRoot)
        {
            if (entry.Status == DigestExecutionStatus.Completed)
            {
                return false;
            }

            entry.Status = DigestExecutionStatus.Failed;
            entry.FailureReason = string.IsNullOrWhiteSpace(reason)
                ? "Upstream Path 2nd execution failed."
                : reason;
            return true;
        }
    }

    public DigestExecutionSnapshot? GetSnapshot(Guid correlationId)
    {
        if (!_entries.TryGetValue(correlationId, out var entry))
        {
            return null;
        }

        lock (entry.SyncRoot)
        {
            return ToSnapshot(entry);
        }
    }

    public IReadOnlyList<DigestExecutionSnapshot> GetAllSnapshots()
    {
        var snapshots = new List<DigestExecutionSnapshot>();
        foreach (var entry in _entries.Values)
        {
            lock (entry.SyncRoot)
            {
                snapshots.Add(ToSnapshot(entry));
            }
        }

        return snapshots.OrderByDescending(s => s.TriggeredAtUtc).ToList();
    }

    private static DigestExecutionSnapshot ToSnapshot(ExecutionEntry entry)
    {
        var pendingSecondPath = entry.Status == DigestExecutionStatus.Failed
            ? []
            : entry.Schedule.SecondPathDispatchedSelections
                .Where(s => !entry.ResolvedReports.ContainsKey(BuildSelectionKey(s.Service, s.CanonicalDataSources)))
                .Select(FormatSelectionLabel)
                .ToList();

        return new DigestExecutionSnapshot(
            CorrelationId: entry.Schedule.CorrelationId,
            UserUuid: entry.Schedule.UserUuid,
            JobId: entry.Schedule.JobId,
            TriggeredAtUtc: entry.Schedule.TriggeredAtUtc,
            EtDate: entry.Schedule.EtDate,
            TimeSlot: entry.Schedule.TimeSlot.Value,
            Status: entry.Status,
            RequestedServices: entry.Schedule.RequestedSelections.Select(FormatSelectionLabel).ToList(),
            FirstPathCachedServices: entry.Schedule.FirstPathCachedSelections.Select(FormatSelectionLabel).ToList(),
            SecondPathDispatchedServices: entry.Schedule.SecondPathDispatchedSelections.Select(FormatSelectionLabel).ToList(),
            PendingSecondPathServices: pendingSecondPath,
            CompletedDigest: entry.CompletedDigest,
            FailureReason: entry.FailureReason,
            RecipientUserName: entry.Schedule.RecipientUserName,
            RecipientEmail: entry.Schedule.RecipientEmail);
    }

    private static DigestEmailPayload BuildPayload(
        ScheduleExecutionResult schedule,
        IReadOnlyDictionary<string, ServiceCombinationReport> resolvedReports,
        DateTimeOffset nowUtc)
    {
        var orderedBlocks = schedule.RequestedSelections
            .Select(sel => resolvedReports[BuildSelectionKey(sel.Service, sel.CanonicalDataSources)])
            .Select(report => new ServiceDigestBlock(
                Service: report.Service,
                SelectedDataSources: report.CanonicalDataSources,
                Analysis: report.Analysis,
                SourcePayloads: report.RawPayloads))
            .ToList();

        var bullish = orderedBlocks.Count(b => string.Equals(b.Analysis.OverallSignal, "BULLISH", StringComparison.OrdinalIgnoreCase));
        var bearish = orderedBlocks.Count(b => string.Equals(b.Analysis.OverallSignal, "BEARISH", StringComparison.OrdinalIgnoreCase));
        var neutral = orderedBlocks.Count(b => string.Equals(b.Analysis.OverallSignal, "NEUTRAL", StringComparison.OrdinalIgnoreCase));

        var headline = $"Market & Intelligence Digest ({orderedBlocks.Count} {(orderedBlocks.Count == 1 ? "Service" : "Services")}) - {schedule.TimeSlot.Value} ET";

        var summary = new DigestExecutiveSummary(
            TotalServices: orderedBlocks.Count,
            FirstPathCacheHits: schedule.FirstPathCachedSelections.Count,
            SecondPathEnriched: schedule.SecondPathDispatchedSelections.Count,
            BullishCount: bullish,
            BearishCount: bearish,
            NeutralCount: neutral,
            Headline: headline);

        return new DigestEmailPayload(
            CorrelationId: schedule.CorrelationId,
            GeneratedAtUtc: nowUtc,
            EtDate: schedule.EtDate,
            TimeSlot: schedule.TimeSlot,
            ServiceBlocks: orderedBlocks,
            ExecutiveSummary: summary,
            RecipientUserName: schedule.RecipientUserName,
            RecipientEmail: schedule.RecipientEmail);
    }

    private static string BuildSelectionKey(ServiceName service, IReadOnlyList<string> canonicalSources) =>
        $"{service.Value}:[{string.Join(",", canonicalSources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))}]";

    private static string FormatSelectionLabel(ServiceSourceSelection sel) =>
        $"{sel.Service.Value} [{sel.CanonicalSourcesKey}]";

    private sealed class ExecutionEntry
    {
        public ExecutionEntry(ScheduleExecutionResult schedule)
        {
            Schedule = schedule;
            Status = schedule.SecondPathDispatchedSelections.Count == 0
                ? DigestExecutionStatus.Completed
                : DigestExecutionStatus.AwaitingSecondPath;
        }

        public object SyncRoot { get; } = new();
        public ScheduleExecutionResult Schedule { get; }
        public Dictionary<string, ServiceCombinationReport> ResolvedReports { get; } = new(StringComparer.OrdinalIgnoreCase);
        public DigestExecutionStatus Status { get; set; }
        public bool Dispatched { get; set; }
        public DigestEmailPayload? CompletedDigest { get; set; }
        public string? FailureReason { get; set; }
    }
}
