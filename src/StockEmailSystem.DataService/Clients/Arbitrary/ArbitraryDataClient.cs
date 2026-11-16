using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.DataService.Clients.Arbitrary;

/// <summary>
/// Hard-typed mock IDataSourceClient for V2 testing and demonstrating pluggable data source extensibility.
/// Always wraps the exact test message in JSON and flows through caching and LLM summarization normally.
/// </summary>
public sealed class ArbitraryDataClient : IDataSourceClient
{
    public const string MockMessage = "SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source";

    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ArbitraryDataClient> _logger;

    public ArbitraryDataClient(
        IOptions<DataSourcesOptions> dataSourcesOptions,
        TimeProvider timeProvider,
        ILogger<ArbitraryDataClient> logger)
    {
        _timeProvider = timeProvider;
        _logger = logger;

        var dsSettings = dataSourcesOptions.Value.ArbitraryDataClient;
        Metadata = new DataSourceMetadata(
            DataSourceId: DataSourceIds.ArbitraryDataClient,
            EndpointUrl: dsSettings.EndpointUrl,
            LlmSummaryPrompt: dsSettings.LlmSummaryPrompt,
            UsesWebhook: dsSettings.UsesWebhook,
            CacheTtl: TimeSpan.FromMinutes(Math.Clamp(dsSettings.CacheTtlMinutes, 1, 1380)));
    }

    public DataSourceMetadata Metadata { get; }

    public bool CanHandleService(ServiceName service) => true;

    public Task<DataSourceFetchBatchResult> FetchAsync(
        DataSourceFetchRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fetchedAt = _timeProvider.GetUtcNow();
        var payloads = new Dictionary<ServiceName, DataSourceRawPayload>();

        foreach (var service in request.Services)
        {
            var payload = new ArbitraryDataPayload(
                Source: DataSourceIds.ArbitraryDataClient,
                Service: service,
                Message: MockMessage,
                GeneratedAtUtc: fetchedAt);

            var rawJson = JsonSerializer.Serialize(new
            {
                dataSource = DataSourceIds.ArbitraryDataClient,
                service = service.Value,
                etDate = request.EtDate.ToString("yyyy-MM-dd"),
                etTimeSlot = request.TimeSlot.Value,
                message = MockMessage,
                generatedAtUtc = fetchedAt
            });

            payloads[service] = new DataSourceRawPayload(
                DataSourceId: DataSourceIds.ArbitraryDataClient,
                Service: service,
                EtDate: request.EtDate,
                TimeSlot: request.TimeSlot,
                RawJson: rawJson,
                FetchedAtUtc: fetchedAt,
                ArbitraryData: payload);
        }

        _logger.LogInformation(
            "[ArbitraryDataClient] Generated mock JSON payloads for {Count} service(s): [{Services}].",
            payloads.Count,
            string.Join(", ", payloads.Keys.Select(k => k.Value)));

        return Task.FromResult(new DataSourceFetchBatchResult(payloads));
    }
}
