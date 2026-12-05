namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Coordination gate states for PostgreSQL two-layer distributed cache rows.
/// </summary>
public enum CacheGateStatus
{
    Pending = 0,
    Ready = 1,
    Failed = 2
}

public static class CacheGateStatusValues
{
    public const string Pending = "PENDING";
    public const string Ready = "READY";
    public const string Failed = "FAILED";

    public static string ToDatabaseValue(CacheGateStatus status) => status switch
    {
        CacheGateStatus.Pending => Pending,
        CacheGateStatus.Ready => Ready,
        CacheGateStatus.Failed => Failed,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported CacheGateStatus.")
    };

    public static CacheGateStatus FromDatabaseValue(string value) => value.Trim().ToUpperInvariant() switch
    {
        Pending => CacheGateStatus.Pending,
        Ready => CacheGateStatus.Ready,
        Failed => CacheGateStatus.Failed,
        _ => throw new InvalidOperationException($"Unknown CacheGateStatus database value '{value}'.")
    };
}
