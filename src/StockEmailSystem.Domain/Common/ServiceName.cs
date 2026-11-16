using System.Text.RegularExpressions;

namespace StockEmailSystem.Domain.Common;

/// <summary>
/// Normalized, validated V2 service identifier following &lt;TARGET&gt;_&lt;KIND&gt; uppercase snake-case
/// (e.g., NVDA_TICKER, MSFT_TICKER, TEST_MOCK, MARKET_EARNINGS).
/// </summary>
public readonly partial record struct ServiceName
{
    public const string TickerSuffix = "_TICKER";

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9.\-]*_[A-Z][A-Z0-9_]*$", RegexOptions.Compiled)]
    private static partial Regex ServicePattern();

    public string Value { get; }

    private ServiceName(string value)
    {
        Value = value;
    }

    public bool IsTickerService => Value.EndsWith(TickerSuffix, StringComparison.Ordinal);

    public bool TryExtractTicker(out TickerSymbol ticker)
    {
        if (IsTickerService)
        {
            var rawSymbol = Value[..^TickerSuffix.Length];
            var parsed = TickerSymbol.Create(rawSymbol);
            if (parsed.IsSuccess)
            {
                ticker = parsed.Value;
                return true;
            }
        }

        ticker = default;
        return false;
    }

    public static Result<ServiceName> Create(string? rawService)
    {
        if (string.IsNullOrWhiteSpace(rawService))
        {
            return Result.Failure<ServiceName>("Service name cannot be empty.");
        }

        var normalized = rawService.Trim().ToUpperInvariant();
        if (normalized.Length > 64 || !ServicePattern().IsMatch(normalized))
        {
            return Result.Failure<ServiceName>(
                $"Invalid service name '{rawService}'. Expected <TARGET>_<KIND> format (e.g., NVDA_TICKER, TEST_MOCK).");
        }

        return Result.Success(new ServiceName(normalized));
    }

    public override string ToString() => Value;
}
