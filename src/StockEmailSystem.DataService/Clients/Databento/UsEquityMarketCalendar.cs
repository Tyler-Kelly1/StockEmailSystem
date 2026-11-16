using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.DataService.Clients.Databento;

/// <summary>
/// Resolves US equity trading days in America/New_York (ET) so Databento historical
/// queries never request dates past the previous completed trading day.
/// </summary>
public static class UsEquityMarketCalendar
{
    public static DateOnly GetPreviousTradingDay(DateTimeOffset utcNow)
    {
        var easternNow = EasternTimeHelper.ToEastern(utcNow);
        var candidate = DateOnly.FromDateTime(easternNow.DateTime).AddDays(-1);

        while (IsMarketClosed(candidate))
        {
            candidate = candidate.AddDays(-1);
        }

        return candidate;
    }

    public static (DateOnly StartInclusive, DateOnly EndExclusive) GetQueryWindow(
        DateTimeOffset utcNow,
        int lookbackDays)
    {
        var previousTradingDay = GetPreviousTradingDay(utcNow);
        var endExclusive = previousTradingDay.AddDays(1);
        var startInclusive = previousTradingDay.AddDays(-Math.Max(lookbackDays, 5));
        return (startInclusive, endExclusive);
    }

    public static bool IsMarketClosed(DateOnly date)
    {
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return true;
        }

        return GetObservedHolidays(date.Year).Contains(date);
    }

    private static HashSet<DateOnly> GetObservedHolidays(int year)
    {
        var holidays = new HashSet<DateOnly>
        {
            // New Year's Day (Jan 1) + check if next year's Jan 1 is observed on Dec 31 of this year
            ObserveWeekendHoliday(new DateOnly(year, 1, 1)),
            // Martin Luther King Jr. Day: 3rd Monday of January
            NthWeekdayOfMonth(year, 1, DayOfWeek.Monday, 3),
            // Presidents' Day: 3rd Monday of February
            NthWeekdayOfMonth(year, 2, DayOfWeek.Monday, 3),
            // Good Friday: 2 days before Easter Sunday
            ComputeEasterSunday(year).AddDays(-2),
            // Memorial Day: Last Monday of May
            LastWeekdayOfMonth(year, 5, DayOfWeek.Monday),
            // Juneteenth National Independence Day (since 2022)
            ObserveWeekendHoliday(new DateOnly(year, 6, 19)),
            // Independence Day (July 4)
            ObserveWeekendHoliday(new DateOnly(year, 7, 4)),
            // Labor Day: 1st Monday of September
            NthWeekdayOfMonth(year, 9, DayOfWeek.Monday, 1),
            // Thanksgiving Day: 4th Thursday of November
            NthWeekdayOfMonth(year, 11, DayOfWeek.Thursday, 4),
            // Christmas Day (Dec 25)
            ObserveWeekendHoliday(new DateOnly(year, 12, 25))
        };

        var nextNewYearsObserved = ObserveWeekendHoliday(new DateOnly(year + 1, 1, 1));
        if (nextNewYearsObserved.Year == year)
        {
            holidays.Add(nextNewYearsObserved);
        }

        return holidays;
    }

    private static DateOnly ObserveWeekendHoliday(DateOnly date) =>
        date.DayOfWeek switch
        {
            DayOfWeek.Saturday => date.AddDays(-1),
            DayOfWeek.Sunday => date.AddDays(1),
            _ => date
        };

    private static DateOnly NthWeekdayOfMonth(int year, int month, DayOfWeek targetDay, int nth)
    {
        var first = new DateOnly(year, month, 1);
        var offset = ((int)targetDay - (int)first.DayOfWeek + 7) % 7;
        return first.AddDays(offset + ((nth - 1) * 7));
    }

    private static DateOnly LastWeekdayOfMonth(int year, int month, DayOfWeek targetDay)
    {
        var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var offset = ((int)last.DayOfWeek - (int)targetDay + 7) % 7;
        return last.AddDays(-offset);
    }

    private static DateOnly ComputeEasterSunday(int year)
    {
        // Anonymous Gregorian algorithm
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var day = ((h + l - 7 * m + 114) % 31) + 1;
        return new DateOnly(year, month, day);
    }
}
