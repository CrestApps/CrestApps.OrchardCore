using System.Globalization;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Recurrence;
using CrestApps.OrchardCore.Payments;
using NodaTime;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// The rules of a booking product's dates: which dates and times are offered, which dates a booking takes, what one unit
/// costs, and what canceling costs. Dates are in the site's time zone.
/// </summary>
public static class BookingSchedule
{
    public const string DateFormat = "yyyy-MM-dd";

    public const string TimeFormat = "yyyy-MM-dd'T'HH:mm";

    /// <summary>
    /// The most weeks apart the times of a series can be.
    /// </summary>
    public const int MaxRepeatWeeks = 52;

    public static bool TryParseDate(string value, out DateOnly date)
        => DateOnly.TryParseExact(value?.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    public static bool TryParseTime(string value, out DateTime local)
        => DateTime.TryParseExact(value?.Trim(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out local);

    public static string ToKey(DateOnly date)
        => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static string ToKey(DateTime local)
        => local.ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Returns the dates a booking takes: the departure, every night from check-in to the night before check-out, or the
    /// time slot. Nothing for dates that don't read right.
    /// </summary>
    public static IReadOnlyList<string> GetSlotKeys(BookingKind kind, string date, string end)
    {
        switch (kind)
        {
            case BookingKind.TimeSlot:
                return TryParseTime(date, out var time) ? [ToKey(time)] : [];

            case BookingKind.Nightly:
                if (!TryParseDate(date, out var checkIn) || !TryParseDate(end, out var checkOut) || checkOut <= checkIn)
                {
                    return [];
                }

                var nights = new List<string>();

                for (var night = checkIn; night < checkOut; night = night.AddDays(1))
                {
                    nights.Add(ToKey(night));
                }

                return nights;

            default:
                return TryParseDate(date, out var departure) ? [ToKey(departure)] : [];
        }
    }

    /// <summary>
    /// Returns the weekly recurrence rule of a time slot that repeats every <paramref name="everyWeeks"/> weeks, until
    /// <paramref name="until"/> or for <paramref name="times"/> times, the first included, such as
    /// <c>FREQ=WEEKLY;INTERVAL=2;COUNT=10</c>.
    /// </summary>
    /// <param name="everyWeeks">Every how many weeks it repeats, from 1 to <see cref="MaxRepeatWeeks"/>.</param>
    /// <param name="times">How many times it takes place, or <see langword="null"/> with <paramref name="until"/>.</param>
    /// <param name="until">The last date it can take place on, or <see langword="null"/> with <paramref name="times"/>.</param>
    public static string GetRepeatRule(int everyWeeks, int? times, DateOnly? until)
    {
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Weekly,
            Interval = Math.Clamp(everyWeeks, 1, MaxRepeatWeeks),
        };

        if (until is { } last)
        {
            rule.Until = last.ToDateTime(TimeOnly.MinValue);
            rule.UntilIsDate = true;
        }
        else
        {
            rule.Count = Math.Max(1, times ?? 1);
        }

        return rule.ToString();
    }

    /// <summary>
    /// Returns the times of a time slot booked to repeat, the first one first, as wall-clock keys in the site's time zone:
    /// a time that repeats keeps its time of day across a daylight-saving change. Returns why it can't, as a code, or
    /// <see langword="null"/>: <c>rule</c> when the rule isn't a weekly rule with a number of times or a last date,
    /// <c>once</c> when it takes place only once, and <c>many</c> when it takes place more than
    /// <paramref name="maxOccurrences"/> times.
    /// </summary>
    /// <param name="date">The first time, as <c>yyyy-MM-ddTHH:mm</c>.</param>
    /// <param name="repeat">The recurrence rule, as <see cref="GetRepeatRule"/> makes it.</param>
    /// <param name="maxOccurrences">The most times the series can take place.</param>
    /// <param name="keys">The times, or nothing.</param>
    public static string GetSeries(string date, string repeat, int maxOccurrences, out IReadOnlyList<string> keys)
    {
        keys = [];

        if (!TryParseTime(date, out var first) || !TryParseRepeat(repeat, out var rule))
        {
            return "rule";
        }

        // One more than the most is read, to tell a series that's too long from one that fits.
        var limit = Math.Max(1, maxOccurrences);
        var times = RecurrenceExpander.GetOccurrences(rule, LocalDateTime.FromDateTime(first), DateTimeZone.Utc)
            .Take(limit + 1)
            .Select(occurrence => ToKey(occurrence.ToDateTimeUnspecified()))
            .ToList();

        if (times.Count < 2)
        {
            return "once";
        }

        if (times.Count > limit)
        {
            return "many";
        }

        keys = times;

        return null;
    }

    /// <summary>
    /// Returns whether a value is a recurrence rule a time slot can repeat by: weekly, every 1 to <see cref="MaxRepeatWeeks"/>
    /// weeks on the first time's day, for a number of times or until a date.
    /// </summary>
    public static bool TryParseRepeat(string repeat, out RecurrenceRule rule)
    {
        if (!RecurrenceRule.TryParse(repeat, out rule, out _) ||
            rule.Frequency != RecurrenceFrequency.Weekly ||
            rule.Interval > MaxRepeatWeeks ||
            !rule.IsFinite ||
            rule.UntilIsUtc ||
            rule.ByDay.Count > 0 ||
            rule.ByMonth.Count > 0 ||
            rule.ByMonthDay.Count > 0 ||
            rule.BySetPosition.Count > 0)
        {
            rule = null;

            return false;
        }

        return true;
    }

    /// <summary>
    /// Returns why one of a series' times can't be booked by the product's rules, as <see cref="Check"/>'s code, with the
    /// first time that can't, or <see langword="null"/> when every time can.
    /// </summary>
    public static (string Problem, string Key) CheckSeries(BookingPart part, IReadOnlyList<string> keys, DateTime localNow)
    {
        foreach (var key in keys ?? [])
        {
            if (Check(part, key, null, localNow) is { } problem)
            {
                return (problem, key);
            }
        }

        return (null, null);
    }

    /// <summary>
    /// Returns the local start of a date or time key.
    /// </summary>
    public static DateTime? GetLocalStart(string slotKey)
        => TryParseTime(slotKey, out var time)
            ? time
            : TryParseDate(slotKey, out var date)
                ? date.ToDateTime(TimeOnly.MinValue)
                : null;

    /// <summary>
    /// Returns when a date or time key starts, in UTC. A start that a daylight-saving change skips moves forward by the
    /// gap, and one that happens twice is the earlier of the two.
    /// </summary>
    public static DateTime? GetStartUtc(string slotKey, TimeZoneInfo timeZone)
        => GetLocalStart(slotKey) is { } local
            ? CalendarTime.ToUtc(local, timeZone)
            : null;

    /// <summary>
    /// Returns the times a product's slots start on a day: from its opening to its closing, every slot's length.
    /// </summary>
    public static IReadOnlyList<DateTime> GetTimes(BookingPart part, DateOnly day)
    {
        var minutes = Math.Max(5, part?.SlotMinutes ?? 60);
        var times = new List<DateTime>();

        foreach (var hours in part?.Hours ?? [])
        {
            if (hours.Day != day.DayOfWeek ||
                !TimeOnly.TryParseExact(hours.Opens, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var opens) ||
                !TimeOnly.TryParseExact(hours.Closes, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var closes))
            {
                continue;
            }

            for (var start = day.ToDateTime(opens); start.AddMinutes(minutes) <= day.ToDateTime(closes); start = start.AddMinutes(minutes))
            {
                times.Add(start);
            }
        }

        return [.. times.Distinct().Order()];
    }

    /// <summary>
    /// Returns why a booking's dates can't be booked by the product's rules, as a code (<c>past</c>, <c>far</c>,
    /// <c>nights</c>, <c>closed</c>), or <see langword="null"/> when they can. A departure's dates are the ones the store
    /// added, which <see cref="BookingCapacityService"/> checks.
    /// </summary>
    public static string Check(BookingPart part, string date, string end, DateTime localNow)
    {
        var keys = GetSlotKeys(part.Kind, date, end);

        if (keys.Count == 0)
        {
            return "closed";
        }

        var today = DateOnly.FromDateTime(localNow);
        var first = GetLocalStart(keys[0]).Value;

        if (part.Kind == BookingKind.TimeSlot ? first <= localNow : DateOnly.FromDateTime(first) < today)
        {
            return "past";
        }

        if (part.Kind != BookingKind.Departure && DateOnly.FromDateTime(first) > today.AddDays(Math.Max(1, part.DaysAhead)))
        {
            return "far";
        }

        if (part.Kind == BookingKind.Nightly && (keys.Count < Math.Max(1, part.MinNights) || keys.Count > Math.Max(part.MinNights, part.MaxNights)))
        {
            return "nights";
        }

        if (part.Kind == BookingKind.TimeSlot && !GetTimes(part, DateOnly.FromDateTime(first)).Contains(first))
        {
            return "closed";
        }

        return null;
    }

    /// <summary>
    /// Returns whether a night is a Friday or a Saturday, priced at the weekend price.
    /// </summary>
    public static bool IsWeekendNight(string slotKey)
        => TryParseDate(slotKey, out var night) && night.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday;

    /// <summary>
    /// Returns what one unit costs: the price of each of its dates, for each person when the price is per person, and
    /// the occupancy's adjustment once, rounded to the currency's precision.
    /// </summary>
    /// <param name="part">The booking part.</param>
    /// <param name="people">How many people a unit is for.</param>
    /// <param name="datePrices">The price of each of the unit's dates.</param>
    /// <param name="adjustment">The occupancy's adjustment.</param>
    /// <param name="currency">The price's currency, or <see langword="null"/> for two decimals.</param>
    public static decimal GetUnitPrice(BookingPart part, int people, IEnumerable<decimal> datePrices, decimal adjustment, string currency = null)
    {
        var prices = datePrices?.Sum() ?? 0m;
        var unit = (part?.PricePerPerson == true ? prices * Math.Max(1, people) : prices) + adjustment;

        return Math.Max(0m, Money.Round(unit, currency));
    }

    /// <summary>
    /// Returns how much of each date one unit takes: a seat for each person on a departure, one otherwise.
    /// </summary>
    public static int GetSeatsPerUnit(BookingKind kind, int people)
        => kind == BookingKind.Departure ? Math.Max(1, people) : 1;

    /// <summary>
    /// Returns the percent of the price the store keeps when a booking is canceled <paramref name="daysBefore"/> days
    /// before its date: the tier for the most days it's still within, or everything closer than every tier. Without
    /// tiers, nothing.
    /// </summary>
    public static decimal GetCancellationFeePercent(IEnumerable<BookingCancellationTier> tiers, int daysBefore)
    {
        var ordered = tiers?.Where(tier => tier is not null && tier.DaysBefore >= 0).OrderByDescending(tier => tier.DaysBefore).ToList();

        if (ordered is not { Count: > 0 })
        {
            return 0m;
        }

        foreach (var tier in ordered)
        {
            if (daysBefore >= tier.DaysBefore)
            {
                return Math.Clamp(tier.FeePercent, 0m, 100m);
            }
        }

        return 100m;
    }

    /// <summary>
    /// Returns what's refunded when a booking is canceled: what was paid toward it, less the fee on its price, rounded
    /// to the currency's precision.
    /// </summary>
    /// <param name="price">The booking's price.</param>
    /// <param name="paid">What was paid toward it.</param>
    /// <param name="feePercent">The cancellation fee, in percent of the price.</param>
    /// <param name="currency">The booking's currency, or <see langword="null"/> for two decimals.</param>
    public static decimal GetRefund(decimal price, decimal paid, decimal feePercent, string currency = null)
    {
        var fee = Money.Round(price * Math.Clamp(feePercent, 0m, 100m) / 100m, currency);

        return Math.Max(0m, Money.Round(paid - fee, currency));
    }

    /// <summary>
    /// Returns when the balance of a booking paid by deposit is due: some days before its date, at the start of the day.
    /// </summary>
    public static DateOnly GetBalanceDueDate(DateOnly start, int daysBefore)
        => start.AddDays(-Math.Max(0, daysBefore));
}
