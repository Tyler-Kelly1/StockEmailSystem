namespace StockEmailSystem.DataService.Configuration;

public sealed class ApiKeysOptions
{
    public const string SectionName = "ApiKeys";

    public string DeepSeek { get; init; } = string.Empty;

    public string Databento { get; init; } = string.Empty;

    public string ApifyTickerSentiment { get; init; } = string.Empty;
}

public sealed class DatabentoOptions
{
    public const string SectionName = "Databento";

    public string BaseUrl { get; init; } = "https://hist.databento.com";

    public string Dataset { get; init; } = "DBEQ.BASIC";

    public string Schema { get; init; } = "ohlcv-1d";

    public int LookbackDays { get; init; } = 10;
}

public sealed class ApifyOptions
{
    public const string SectionName = "Apify";

    public string BaseUrl { get; init; } = "https://api.apify.com/v2";

    public string ActorId { get; init; } = "benthepythondev~stock-sentiment-intelligence";

    public string? WebhookCallbackUrl { get; init; }

    public string? WebhookSecret { get; init; }

    public int WebhookTimeoutSeconds { get; init; } = 300;

    public bool EnablePollingFallback { get; init; } = true;

    public int PollIntervalSeconds { get; init; } = 5;
}

/// <summary>
/// Per-data-source settings injected from appsettings.test.json / appsettings.production.json
/// under the "DataSources" section (EndpointUrl, UsesWebhook, CacheTtlMinutes, LlmSummaryPrompt).
/// </summary>
public sealed class DataSourcesOptions
{
    public const string SectionName = "DataSources";

    public DataSourceClientSettings Databento { get; init; } = new()
    {
        EndpointUrl = "https://hist.databento.com/v0/timeseries.get_range",
        UsesWebhook = false,
        CacheTtlMinutes = 720,
        LlmSummaryPrompt = "Databento provides daily OHLCV stock bars (open, high, low, close, previousClose, dailyChangePercent, volume) in USD. Focus on price trend, session range, close vs. previous close movement, and trading volume."
    };

    public DataSourceClientSettings ApifySentiment { get; init; } = new()
    {
        EndpointUrl = "https://api.apify.com/v2/acts/benthepythondev~stock-sentiment-intelligence/runs",
        UsesWebhook = true,
        CacheTtlMinutes = 180,
        LlmSummaryPrompt = "ApifySentiment provides Reddit retail sentiment metrics (mentions_24h, mentions_24h_ago, mention_change_pct, upvotes_24h, rank, rank_24h_ago, rank_change, engagement_ratio, sentiment_signal). Focus on social momentum, discussion volume shifts, and community conviction."
    };

    public DataSourceClientSettings ArbitraryDataClient { get; init; } = new()
    {
        EndpointUrl = "internal://mock/arbitrary-data",
        UsesWebhook = false,
        CacheTtlMinutes = 60,
        LlmSummaryPrompt = "ArbitraryDataClient provides a mock JSON test feed containing a source label, service name, timestamp, and message field. Summarize the exact message clearly and note that it came from the test mock data source."
    };

    public DataSourceClientSettings? GetSettings(string dataSourceId) =>
        dataSourceId switch
        {
            var s when string.Equals(s, Domain.Common.DataSourceIds.Databento, StringComparison.OrdinalIgnoreCase) => Databento,
            var s when string.Equals(s, Domain.Common.DataSourceIds.ApifySentiment, StringComparison.OrdinalIgnoreCase) => ApifySentiment,
            var s when string.Equals(s, Domain.Common.DataSourceIds.ArbitraryDataClient, StringComparison.OrdinalIgnoreCase) => ArbitraryDataClient,
            _ => null
        };
}

public sealed class DataSourceClientSettings
{
    public string EndpointUrl { get; init; } = string.Empty;

    public bool UsesWebhook { get; init; }

    public int CacheTtlMinutes { get; init; } = 180;

    public string LlmSummaryPrompt { get; init; } = string.Empty;
}
