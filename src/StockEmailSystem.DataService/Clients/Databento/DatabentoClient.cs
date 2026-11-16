using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.DataService.Clients.Databento;

/// <summary>
/// Hard-typed Databento IDataSourceClient implementation (https://hist.databento.com/v0/timeseries.get_range).
/// Parses NDJSON ohlcv-1d records using decimal precision and wraps each service snapshot in JSON.
/// </summary>
public sealed class DatabentoClient : IDatabentoClient, IDataSourceClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly HttpClient _httpClient;
    private readonly ApiKeysOptions _apiKeys;
    private readonly DatabentoOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DatabentoClient> _logger;

    public DatabentoClient(
        HttpClient httpClient,
        IOptions<ApiKeysOptions> apiKeys,
        IOptions<DatabentoOptions> options,
        IOptions<DataSourcesOptions> dataSourcesOptions,
        TimeProvider timeProvider,
        ILogger<DatabentoClient> logger)
    {
        _httpClient = httpClient;
        _apiKeys = apiKeys.Value;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;

        var dsSettings = dataSourcesOptions.Value.Databento;
        Metadata = new DataSourceMetadata(
            DataSourceId: DataSourceIds.Databento,
            EndpointUrl: dsSettings.EndpointUrl,
            LlmSummaryPrompt: dsSettings.LlmSummaryPrompt,
            UsesWebhook: dsSettings.UsesWebhook,
            CacheTtl: TimeSpan.FromMinutes(Math.Clamp(dsSettings.CacheTtlMinutes, 1, 1380)));
    }

    public DataSourceMetadata Metadata { get; }

    public bool CanHandleService(ServiceName service) => service.TryExtractTicker(out _);

    public async Task<DataSourceFetchBatchResult> FetchAsync(
        DataSourceFetchRequest request,
        CancellationToken cancellationToken = default)
    {
        var tickerToService = new Dictionary<TickerSymbol, ServiceName>();
        foreach (var service in request.Services)
        {
            if (service.TryExtractTicker(out var ticker))
            {
                tickerToService[ticker] = service;
            }
        }

        if (tickerToService.Count == 0)
        {
            return new DataSourceFetchBatchResult(new Dictionary<ServiceName, DataSourceRawPayload>());
        }

        var snapshots = await GetPriceSnapshotsAsync(tickerToService.Keys.ToList(), cancellationToken);
        var fetchedAt = _timeProvider.GetUtcNow();
        var payloads = new Dictionary<ServiceName, DataSourceRawPayload>();

        foreach (var (ticker, snapshot) in snapshots)
        {
            if (!tickerToService.TryGetValue(ticker, out var service))
            {
                continue;
            }

            var rawJson = JsonSerializer.Serialize(new
            {
                dataSource = DataSourceIds.Databento,
                service = service.Value,
                ticker = snapshot.Ticker.Value,
                barTimestampUtc = snapshot.BarTimestampUtc,
                open = snapshot.Open,
                high = snapshot.High,
                low = snapshot.Low,
                close = snapshot.Close,
                previousClose = snapshot.PreviousClose,
                dailyChangePercent = snapshot.DailyChangePercent,
                volume = snapshot.Volume
            });

            payloads[service] = new DataSourceRawPayload(
                DataSourceId: DataSourceIds.Databento,
                Service: service,
                EtDate: request.EtDate,
                TimeSlot: request.TimeSlot,
                RawJson: rawJson,
                FetchedAtUtc: fetchedAt,
                PriceSnapshot: snapshot);
        }

        return new DataSourceFetchBatchResult(payloads);
    }

    public async Task<IReadOnlyDictionary<TickerSymbol, StockPriceSnapshot>> GetPriceSnapshotsAsync(
        IReadOnlyList<TickerSymbol> tickers,
        CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<TickerSymbol, StockPriceSnapshot>();
        if (tickers.Count == 0)
        {
            return results;
        }

        if (string.IsNullOrWhiteSpace(_apiKeys.Databento))
        {
            throw new InvalidOperationException(
                "Databento API key is not configured under 'ApiKeys:Databento' in appsettings.");
        }

        var symbolsCsv = string.Join(",", tickers.Select(t => t.Value));
        var nowUtc = _timeProvider.GetUtcNow();
        var (startDate, endExclusiveDate) = UsEquityMarketCalendar.GetQueryWindow(nowUtc, _options.LookbackDays);
        var startUtc = startDate.ToString("yyyy-MM-dd");
        var endUtc = endExclusiveDate.ToString("yyyy-MM-dd");

        var basicAuthHeader = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_apiKeys.Databento}:")));

        var requestUri = BuildTimeseriesUri(symbolsCsv, startUtc, endUtc);

        _logger.LogInformation(
            "Fetching Databento {Schema} bars from dataset {Dataset} for symbols [{Symbols}] ({Start} to {End})",
            _options.Schema,
            _options.Dataset,
            symbolsCsv,
            startUtc,
            endUtc);

        using var response = await SendWithRetryAndBoundClampAsync(
            symbolsCsv,
            startDate,
            endUtc,
            requestUri,
            basicAuthHeader,
            cancellationToken);

        var rawBars = new List<DatabentoOhlcvRecord>();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var bar = JsonSerializer.Deserialize<DatabentoOhlcvRecord>(line, JsonOptions);
            if (bar is not null && !string.IsNullOrWhiteSpace(bar.Symbol))
            {
                rawBars.Add(bar);
            }
        }

        foreach (var symbolGroup in rawBars.GroupBy(b => b.Symbol!, StringComparer.OrdinalIgnoreCase))
        {
            var tickerResult = TickerSymbol.Create(symbolGroup.Key);
            if (tickerResult.IsFailure)
            {
                continue;
            }

            var dailyAggregates = symbolGroup
                .Where(b => b.Header is not null)
                .GroupBy(b => b.Header!.TsEvent.UtcDateTime.Date)
                .OrderBy(g => g.Key)
                .Select(dayGroup =>
                {
                    var primaryVenue = dayGroup.OrderByDescending(x => x.Volume).First();
                    var totalVolume = dayGroup.Sum(x => x.Volume);
                    return new
                    {
                        TimestampUtc = primaryVenue.Header!.TsEvent,
                        primaryVenue.Open,
                        High = dayGroup.Max(x => x.High),
                        Low = dayGroup.Min(x => x.Low),
                        primaryVenue.Close,
                        Volume = totalVolume
                    };
                })
                .ToList();

            if (dailyAggregates.Count == 0)
            {
                continue;
            }

            var latest = dailyAggregates[^1];
            var previous = dailyAggregates.Count >= 2 ? dailyAggregates[^2] : null;
            decimal? previousClose = previous?.Close;
            decimal? changePercent = previousClose is > 0m
                ? Math.Round(((latest.Close - previousClose.Value) / previousClose.Value) * 100m, 4)
                : null;

            results[tickerResult.Value] = new StockPriceSnapshot(
                Ticker: tickerResult.Value,
                BarTimestampUtc: latest.TimestampUtc,
                Open: latest.Open,
                High: latest.High,
                Low: latest.Low,
                Close: latest.Close,
                PreviousClose: previousClose,
                DailyChangePercent: changePercent,
                Volume: latest.Volume);
        }

        _logger.LogInformation(
            "Resolved {ResolvedCount}/{RequestedCount} Databento price snapshots.",
            results.Count,
            tickers.Count);

        return results;
    }

    private string BuildTimeseriesUri(string symbolsCsv, string startUtc, string endUtc) =>
        $"/v0/timeseries.get_range?dataset={Uri.EscapeDataString(_options.Dataset)}" +
        $"&symbols={Uri.EscapeDataString(symbolsCsv)}" +
        $"&schema={Uri.EscapeDataString(_options.Schema)}" +
        $"&start={Uri.EscapeDataString(startUtc)}" +
        $"&end={Uri.EscapeDataString(endUtc)}" +
        "&encoding=json&pretty_px=true&pretty_ts=true&map_symbols=true";

    private async Task<HttpResponseMessage> SendWithRetryAndBoundClampAsync(
        string symbolsCsv,
        DateOnly startDate,
        string initialEndUtc,
        string initialRequestUri,
        AuthenticationHeaderValue authorizationHeader,
        CancellationToken cancellationToken)
    {
        const int maxAttempts = 3;
        var currentUri = initialRequestUri;
        var clampedBound = false;

        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, currentUri);
            request.Headers.Authorization = authorizationHeader;

            try
            {
                var response = await _httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);

                if (response.IsSuccessStatusCode)
                {
                    return response;
                }

                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                var statusCode = response.StatusCode;

                if (!clampedBound &&
                    statusCode == HttpStatusCode.UnprocessableEntity &&
                    TryExtractAvailableEnd(errorBody, out var availableEndUtc))
                {
                    clampedBound = true;
                    var clampedEnd = availableEndUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");
                    var effectiveStart = startDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) < availableEndUtc.UtcDateTime
                        ? startDate
                        : DateOnly.FromDateTime(availableEndUtc.UtcDateTime.AddDays(-Math.Max(_options.LookbackDays, 5)));
                    var effectiveStartStr = effectiveStart.ToString("yyyy-MM-dd");

                    _logger.LogWarning(
                        "Databento reported available_end={AvailableEnd} (requested end={RequestedEnd}). Clamping query window to {Start}..{End} and retrying.",
                        clampedEnd,
                        initialEndUtc,
                        effectiveStartStr,
                        clampedEnd);

                    response.Dispose();
                    currentUri = BuildTimeseriesUri(symbolsCsv, effectiveStartStr, clampedEnd);
                    continue;
                }

                if (attempt < maxAttempts && IsTransientStatusCode(statusCode))
                {
                    var delay = TimeSpan.FromSeconds(attempt * 2);
                    _logger.LogWarning(
                        "Databento transient failure (HTTP {StatusCode}) on attempt {Attempt}/{MaxAttempts}. Retrying in {DelaySeconds}s: {ErrorBody}",
                        (int)statusCode,
                        attempt,
                        maxAttempts,
                        delay.TotalSeconds,
                        errorBody);

                    response.Dispose();
                    await Task.Delay(delay, _timeProvider, cancellationToken);
                    continue;
                }

                _logger.LogError(
                    "Databento request failed with status {StatusCode}: {ErrorBody}",
                    (int)statusCode,
                    errorBody);
                response.EnsureSuccessStatusCode();
                return response;
            }
            catch (HttpRequestException ex) when (attempt < maxAttempts && !cancellationToken.IsCancellationRequested)
            {
                var delay = TimeSpan.FromSeconds(attempt * 2);
                _logger.LogWarning(
                    ex,
                    "Databento HTTP exception on attempt {Attempt}/{MaxAttempts}. Retrying in {DelaySeconds}s.",
                    attempt,
                    maxAttempts,
                    delay.TotalSeconds);

                await Task.Delay(delay, _timeProvider, cancellationToken);
            }
        }
    }

    private static bool TryExtractAvailableEnd(string errorBody, out DateTimeOffset availableEndUtc)
    {
        availableEndUtc = default;
        if (string.IsNullOrWhiteSpace(errorBody))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(errorBody);
            if (doc.RootElement.TryGetProperty("detail", out var detail) &&
                detail.TryGetProperty("case", out var caseProp) &&
                string.Equals(caseProp.GetString(), "data_end_after_available_end", StringComparison.OrdinalIgnoreCase) &&
                detail.TryGetProperty("payload", out var payload) &&
                payload.TryGetProperty("available_end", out var availableEndProp) &&
                availableEndProp.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(availableEndProp.GetString(), out var parsed))
            {
                availableEndUtc = parsed;
                return true;
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return false;
    }

    private static bool IsTransientStatusCode(HttpStatusCode statusCode) =>
        statusCode == HttpStatusCode.RequestTimeout ||
        statusCode == HttpStatusCode.TooManyRequests ||
        (int)statusCode >= 500;

    internal sealed record DatabentoRecordHeader(
        [property: JsonPropertyName("ts_event")] DateTimeOffset TsEvent,
        [property: JsonPropertyName("rtype")] int RType,
        [property: JsonPropertyName("publisher_id")] int PublisherId,
        [property: JsonPropertyName("instrument_id")] long InstrumentId);

    internal sealed record DatabentoOhlcvRecord(
        [property: JsonPropertyName("hd")] DatabentoRecordHeader? Header,
        [property: JsonPropertyName("open")] decimal Open,
        [property: JsonPropertyName("high")] decimal High,
        [property: JsonPropertyName("low")] decimal Low,
        [property: JsonPropertyName("close")] decimal Close,
        [property: JsonPropertyName("volume")] long Volume,
        [property: JsonPropertyName("symbol")] string? Symbol);
}
