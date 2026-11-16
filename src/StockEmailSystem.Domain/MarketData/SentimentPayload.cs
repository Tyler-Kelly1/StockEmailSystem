using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Domain.MarketData;

/// <summary>
/// Normalized Reddit sentiment payload returned by the Apify stock-sentiment-intelligence actor.
/// Matches API Schemas/SentimentDatasetItemSample.json.
/// </summary>
public sealed record SentimentPayload(
    TickerSymbol Ticker,
    string Name,
    int Rank,
    int Mentions24h,
    int Upvotes24h,
    int? Rank24hAgo,
    int? Mentions24hAgo,
    decimal MentionChangePercent,
    int RankChange,
    decimal EngagementRatio,
    string SentimentSignal,
    string Source,
    DateTimeOffset ScrapedAtUtc);
