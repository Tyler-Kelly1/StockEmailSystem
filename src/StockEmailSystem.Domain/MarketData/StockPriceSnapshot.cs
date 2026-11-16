using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Domain.MarketData;

/// <summary>
/// Normalized daily price and volume snapshot fetched from Databento (ohlcv-1d).
/// Uses decimal exclusively for all price and percentage fields.
/// </summary>
public sealed record StockPriceSnapshot(
    TickerSymbol Ticker,
    DateTimeOffset BarTimestampUtc,
    decimal Open,
    decimal High,
    decimal Low,
    decimal Close,
    decimal? PreviousClose,
    decimal? DailyChangePercent,
    long Volume);
