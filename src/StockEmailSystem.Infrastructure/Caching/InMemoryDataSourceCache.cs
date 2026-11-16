using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.Infrastructure.Caching;

/// <summary>
/// Thread-safe in-memory implementation of IDataSourceCache storing both:
/// 1. Raw per-source payloads keyed per (dataSource, service, ET date + 30-min slot)
/// 2. Combination LLM reports keyed per (service, canonical sorted [sources], ET date + 30-min slot, promptHash)
/// Redis integration is future pre-production work.
/// </summary>
public sealed class InMemoryDataSourceCache : IDataSourceCache
{
    private readonly ConcurrentDictionary<string, CacheEntry<DataSourceRawPayload>> _rawCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CacheEntry<ServiceCombinationReport>> _reportCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly IPromptVersionProvider _promptVersionProvider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<InMemoryDataSourceCache> _logger;

    public InMemoryDataSourceCache(
        IPromptVersionProvider promptVersionProvider,
        TimeProvider timeProvider,
        ILogger<InMemoryDataSourceCache> logger)
    {
        _promptVersionProvider = promptVersionProvider;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public Task<DataSourceCachePartitionResult> PartitionServiceRequestsAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> selections,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var now = _timeProvider.GetUtcNow();
        var cached = new List<ServiceSourceSelection>();
        var missing = new List<ServiceSourceSelection>();

        foreach (var selection in selections)
        {
            var promptHash = _promptVersionProvider.ComputeCombinationPromptHash(selection.CanonicalDataSources);
            var key = BuildReportKey(selection.Service, selection.CanonicalSourcesKey, etDate, timeSlot, promptHash);

            if (TryGetValid(_reportCache, key, now, out _))
            {
                cached.Add(selection);
            }
            else
            {
                missing.Add(selection);
            }
        }

        _logger.LogInformation(
            "[Data Source Cache] Partitioned {Total} service selection(s) for {EtDate} {Slot} ET: {CachedCount} Path 1st hit(s), {MissingCount} Path 2nd miss(es).",
            selections.Count,
            etDate.ToString("yyyy-MM-dd"),
            timeSlot.Value,
            cached.Count,
            missing.Count);

        return Task.FromResult(new DataSourceCachePartitionResult(cached, missing));
    }

    public Task<IReadOnlyList<ServiceCombinationReport>> GetCombinationReportsAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<ServiceSourceSelection> selections,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var now = _timeProvider.GetUtcNow();
        var results = new List<ServiceCombinationReport>();

        foreach (var selection in selections)
        {
            var promptHash = _promptVersionProvider.ComputeCombinationPromptHash(selection.CanonicalDataSources);
            var key = BuildReportKey(selection.Service, selection.CanonicalSourcesKey, etDate, timeSlot, promptHash);
            if (TryGetValid(_reportCache, key, now, out var report) && report is not null)
            {
                results.Add(report);
            }
        }

        return Task.FromResult<IReadOnlyList<ServiceCombinationReport>>(results);
    }

    public Task SetCombinationReportAsync(
        ServiceCombinationReport report,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ttl <= TimeSpan.Zero)
        {
            return Task.CompletedTask;
        }

        var canonicalSourcesKey = string.Join(",", report.CanonicalDataSources);
        var key = BuildReportKey(report.Service, canonicalSourcesKey, report.EtDate, report.TimeSlot, report.PromptHash);
        var expiresAt = _timeProvider.GetUtcNow().Add(ttl);
        _reportCache[key] = new CacheEntry<ServiceCombinationReport>(report, expiresAt);

        _logger.LogInformation(
            "[Data Source Cache] Stored combination LLM report: {Key} (Expires: {ExpiresAt:O}).",
            key,
            expiresAt);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<ServiceName, DataSourceRawPayload>> GetRawPayloadsAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string dataSourceId,
        IReadOnlyList<ServiceName> services,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var now = _timeProvider.GetUtcNow();
        var results = new Dictionary<ServiceName, DataSourceRawPayload>();

        foreach (var service in services)
        {
            var key = BuildRawKey(dataSourceId, service, etDate, timeSlot);
            if (TryGetValid(_rawCache, key, now, out var payload) && payload is not null)
            {
                results[service] = payload;
            }
        }

        return Task.FromResult<IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>(results);
    }

    public Task SetRawPayloadsAsync(
        IReadOnlyList<DataSourceRawPayload> payloads,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ttl <= TimeSpan.Zero || payloads.Count == 0)
        {
            return Task.CompletedTask;
        }

        var expiresAt = _timeProvider.GetUtcNow().Add(ttl);
        foreach (var payload in payloads)
        {
            var key = BuildRawKey(payload.DataSourceId, payload.Service, payload.EtDate, payload.TimeSlot);
            _rawCache[key] = new CacheEntry<DataSourceRawPayload>(payload, expiresAt);
        }

        _logger.LogInformation(
            "[Data Source Cache] Stored {Count} raw payload(s) (TTL: {TtlMinutes}m).",
            payloads.Count,
            ttl.TotalMinutes);

        return Task.CompletedTask;
    }

    public static string BuildRawKey(string dataSourceId, ServiceName service, DateOnly etDate, TriggerTimeSlot timeSlot) =>
        $"datasource:raw:{dataSourceId}:{service.Value}:{etDate:yyyy-MM-dd}T{timeSlot.Value}";

    public static string BuildReportKey(
        ServiceName service,
        string canonicalSourcesKey,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash) =>
        $"datasource:report:{service.Value}:[{canonicalSourcesKey}]:{etDate:yyyy-MM-dd}T{timeSlot.Value}:{promptHash}";

    private static bool TryGetValid<T>(
        ConcurrentDictionary<string, CacheEntry<T>> store,
        string key,
        DateTimeOffset now,
        out T? value)
    {
        if (store.TryGetValue(key, out var entry))
        {
            if (entry.ExpiresAtUtc > now)
            {
                value = entry.Value;
                return true;
            }

            store.TryRemove(key, out _);
        }

        value = default;
        return false;
    }

    private sealed record CacheEntry<T>(T Value, DateTimeOffset ExpiresAtUtc);
}

public sealed class FallbackPromptVersionProvider : IPromptVersionProvider
{
    public string ComputeCombinationPromptHash(IReadOnlyList<string> canonicalDataSources)
    {
        var input = string.Join("|", canonicalDataSources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }
}
