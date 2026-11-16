using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.Domain.MarketData;

/// <summary>
/// Normalized payload returned by the mock ArbitraryDataClient for testing V2 extensibility.
/// </summary>
public sealed record ArbitraryDataPayload(
    string Source,
    ServiceName Service,
    string Message,
    DateTimeOffset GeneratedAtUtc);
