namespace StockEmailSystem.Domain.Common;

/// <summary>
/// Canonical identifiers for hard-typed V2 external data sources.
/// </summary>
public static class DataSourceIds
{
    public const string Databento = "Databento";
    public const string ApifySentiment = "ApifySentiment";
    public const string ArbitraryDataClient = "ArbitraryDataClient";

    public static readonly IReadOnlyList<string> All =
    [
        Databento,
        ApifySentiment,
        ArbitraryDataClient
    ];

    public static string? NormalizeCanonical(string? rawDataSource)
    {
        if (string.IsNullOrWhiteSpace(rawDataSource))
        {
            return null;
        }

        var trimmed = rawDataSource.Trim();
        return All.FirstOrDefault(known => string.Equals(known, trimmed, StringComparison.OrdinalIgnoreCase));
    }
}
