using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.DataService.Clients.Databento;

/// <summary>
/// Abstraction for fetching daily OHLCV stock price snapshots from Databento.
/// </summary>
public interface IDatabentoClient
{
    Task<IReadOnlyDictionary<TickerSymbol, StockPriceSnapshot>> GetPriceSnapshotsAsync(
        IReadOnlyList<TickerSymbol> tickers,
        CancellationToken cancellationToken = default);
}
