namespace StockEmailSystem.Domain.Common;

/// <summary>
/// Resolves the Eastern Time (America/New_York) time zone consistently across scheduling, caching, and rendering.
/// </summary>
public static class EasternTimeHelper
{
    public static TimeZoneInfo EasternTimeZone { get; } = ResolveEasternTimeZone();

    public static DateTimeOffset ToEastern(DateTimeOffset utcOrOffset) =>
        TimeZoneInfo.ConvertTime(utcOrOffset, EasternTimeZone);

    private static TimeZoneInfo ResolveEasternTimeZone()
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById("America/New_York", out var iana))
        {
            return iana;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById("Eastern Standard Time", out var windows))
        {
            return windows;
        }

        return TimeZoneInfo.Utc;
    }
}
