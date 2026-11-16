using System.Text.RegularExpressions;

namespace StockEmailSystem.Domain.Common;

/// <summary>
/// Normalized, validated stock ticker symbol value object (e.g., "NVDA", "AAPL", "BRK.B").
/// </summary>
public readonly partial record struct TickerSymbol
{
    [GeneratedRegex(@"^[A-Z]{1,6}([.\-][A-Z]{1,2})?$", RegexOptions.Compiled)]
    private static partial Regex TickerPattern();

    public string Value { get; }

    private TickerSymbol(string value)
    {
        Value = value;
    }

    public static Result<TickerSymbol> Create(string? rawTicker)
    {
        if (string.IsNullOrWhiteSpace(rawTicker))
        {
            return Result.Failure<TickerSymbol>("Ticker symbol cannot be empty.");
        }

        var normalized = rawTicker.Trim().ToUpperInvariant();
        if (normalized.StartsWith('$'))
        {
            normalized = normalized[1..].Trim();
        }

        if (!TickerPattern().IsMatch(normalized))
        {
            return Result.Failure<TickerSymbol>(
                $"Invalid ticker symbol format: '{rawTicker}'. Expected 1-6 letters (e.g., NVDA, AAPL, BRK.B).");
        }

        return Result.Success(new TickerSymbol(normalized));
    }

    public static Result<IReadOnlyList<TickerSymbol>> CreateMany(IEnumerable<string>? rawTickers)
    {
        if (rawTickers is null)
        {
            return Result.Failure<IReadOnlyList<TickerSymbol>>("Ticker list cannot be null.");
        }

        var normalizedList = new List<TickerSymbol>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in rawTickers)
        {
            var result = Create(raw);
            if (result.IsFailure)
            {
                return Result.Failure<IReadOnlyList<TickerSymbol>>(result.Error!);
            }

            if (seen.Add(result.Value.Value))
            {
                normalizedList.Add(result.Value);
            }
        }

        if (normalizedList.Count == 0)
        {
            return Result.Failure<IReadOnlyList<TickerSymbol>>("At least one valid target stock ticker is required.");
        }

        return Result.Success<IReadOnlyList<TickerSymbol>>(normalizedList);
    }

    public override string ToString() => Value;
}
