using System.Globalization;

namespace StockEmailSystem.Domain.Common;

/// <summary>
/// Represents a 24-hour America/New_York (ET) 30-minute trigger slot (:00 or :30 only, e.g., "08:00", "16:30").
/// </summary>
public readonly record struct TriggerTimeSlot : IComparable<TriggerTimeSlot>
{
    public string Value { get; }

    public TimeOnly Time { get; }

    private TriggerTimeSlot(string value, TimeOnly time)
    {
        Value = value;
        Time = time;
    }

    public static IReadOnlyList<TriggerTimeSlot> AllSlots { get; } = Enumerable.Range(0, 48)
        .Select(index =>
        {
            var hour = index / 2;
            var minute = (index % 2) * 30;
            var time = new TimeOnly(hour, minute);
            return new TriggerTimeSlot(time.ToString("HH:mm", CultureInfo.InvariantCulture), time);
        })
        .ToList();

    public static Result<TriggerTimeSlot> Create(string? rawTimeSlot)
    {
        if (string.IsNullOrWhiteSpace(rawTimeSlot))
        {
            return Result.Failure<TriggerTimeSlot>("triggerTimeStamp cannot be empty.");
        }

        var trimmed = rawTimeSlot.Trim();
        if (!TimeOnly.TryParseExact(
                trimmed,
                ["HH:mm", "H:mm", "HH:mm:ss", "H:mm:ss"],
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            return Result.Failure<TriggerTimeSlot>(
                $"Invalid triggerTimeStamp '{rawTimeSlot}'. Expected 24-hour HH:mm format in 30-minute increments (e.g., 08:00, 08:30, 14:00).");
        }

        if (parsed.Second != 0 || (parsed.Minute != 0 && parsed.Minute != 30))
        {
            return Result.Failure<TriggerTimeSlot>(
                $"Invalid triggerTimeStamp '{rawTimeSlot}'. Only 30-minute increments (:00 or :30) are allowed.");
        }

        var canonical = parsed.ToString("HH:mm", CultureInfo.InvariantCulture);
        return Result.Success(new TriggerTimeSlot(canonical, new TimeOnly(parsed.Hour, parsed.Minute)));
    }

    public static (DateOnly EtDate, TriggerTimeSlot Slot) FromUtcTimestamp(DateTimeOffset utcTimestamp)
    {
        var eastern = EasternTimeHelper.ToEastern(utcTimestamp);
        var snappedMinute = eastern.Minute >= 30 ? 30 : 0;
        var slotTime = new TimeOnly(eastern.Hour, snappedMinute);
        var canonical = slotTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        return (DateOnly.FromDateTime(eastern.DateTime), new TriggerTimeSlot(canonical, slotTime));
    }

    public int CompareTo(TriggerTimeSlot other) => Time.CompareTo(other.Time);

    public override string ToString() => Value;
}
