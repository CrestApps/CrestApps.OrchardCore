using System.Globalization;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// A booking on a cart line: its date (or dates) and occupancy are checked when it's added, it's priced for its dates
/// and the people in it, it can't be bought beyond what's left on its dates, and it reads as when and for whom.
/// </summary>
internal sealed class BookingCartLineHandler : ICartLineHandler
{
    private readonly BookingCapacityService _capacity;
    private readonly BookingPricing _pricing;
    private readonly SignedTokenService _tokens;
    private readonly IBookingWaitlistStore _waitlist;
    private readonly global::OrchardCore.Modules.IClock _clock;

    internal readonly IStringLocalizer S;

    public BookingCartLineHandler(
        BookingCapacityService capacity,
        BookingPricing pricing,
        IStringLocalizer<BookingCartLineHandler> stringLocalizer,
        SignedTokenService tokens = null,
        IBookingWaitlistStore waitlist = null,
        global::OrchardCore.Modules.IClock clock = null)
    {
        _capacity = capacity;
        _pricing = pricing;
        S = stringLocalizer;
        _tokens = tokens;
        _waitlist = waitlist;
        _clock = clock;
    }

    // Before add-ons, which can be priced per person.
    public int Order
        => 10;

    public async Task PrepareAsync(CartLinePrepareContext context, CancellationToken cancellationToken = default)
    {
        if (context.ContentItem?.TryGet<BookingPart>(out var part) != true)
        {
            return;
        }

        context.PostedDetails.TryGetValue(BookingsConstants.Details.Date, out var date);
        context.PostedDetails.TryGetValue(BookingsConstants.Details.End, out var end);
        context.PostedDetails.TryGetValue(BookingsConstants.Details.Occupancy, out var occupancyId);

        if (string.IsNullOrWhiteSpace(date))
        {
            context.Refuse(part.Kind switch
            {
                BookingKind.Nightly => S["Choose your dates for {0}.", context.Title],
                BookingKind.TimeSlot => S["Choose a time for {0}.", context.Title],
                _ => S["Choose a date for {0}.", context.Title],
            });

            return;
        }

        date = date.Trim();
        end = part.Kind == BookingKind.Nightly ? end?.Trim() : null;

        switch (BookingSchedule.Check(part, date, end, await _capacity.GetLocalNowAsync()))
        {
            case "past":
                context.Refuse(S["That date has passed. Choose another for {0}.", context.Title]);
                return;
            case "far":
                context.Refuse(S["{0} can be booked up to {1} days ahead.", context.Title, part.DaysAhead]);
                return;
            case "nights":
                context.Refuse(S["A stay at {0} is {1} to {2} nights.", context.Title, Math.Max(1, part.MinNights), Math.Max(part.MinNights, part.MaxNights)]);
                return;
            case "closed":
                context.Refuse(S["{0} can't be booked then. Choose another date.", context.Title]);
                return;
        }

        // A time slot booked to repeat: every one of its times must be bookable by the product's rules.
        var (repeat, repeatProblem) = ReadRepeat(context.PostedDetails, context.Title);

        if (repeatProblem is not null)
        {
            context.Refuse(repeatProblem);

            return;
        }

        if (repeat is not null)
        {
            if (part.Kind != BookingKind.TimeSlot || part.MaxOccurrences < 2)
            {
                context.Refuse(S["{0} can't be booked to repeat.", context.Title]);

                return;
            }

            switch (BookingSchedule.GetSeries(date, repeat, part.MaxOccurrences, out var times))
            {
                case "rule":
                    context.Refuse(S["Choose how often {0} repeats, and how many times or until when.", context.Title]);
                    return;
                case "once":
                    context.Refuse(S["A booking of {0} that repeats takes place at least twice. Choose more times or a later last date.", context.Title]);
                    return;
                case "many":
                    context.Refuse(S["{0} can repeat up to {1} times. Choose fewer times or an earlier last date.", context.Title, part.MaxOccurrences]);
                    return;
            }

            var (problem, key) = BookingSchedule.CheckSeries(part, times, await _capacity.GetLocalNowAsync());

            switch (problem)
            {
                case "far":
                    context.Refuse(S["{0} can be booked up to {1} days ahead, so it can't take place on {2}. Choose fewer times or an earlier last date.", context.Title, part.DaysAhead, DescribeTime(key)]);
                    return;
                case not null:
                    context.Refuse(S["{0} can't be booked on {1}. Choose another time.", context.Title, DescribeTime(key)]);
                    return;
            }

            context.Details[BookingsConstants.Details.Repeat] = repeat;
        }

        var occupancies = GetOccupancies(part);

        if (occupancies.Count > 0)
        {
            var occupancy = occupancies.FirstOrDefault(candidate => string.Equals(candidate.Id, occupancyId, StringComparison.Ordinal)) ??
                (occupancies.Count == 1 ? occupancies[0] : null);

            if (occupancy is null)
            {
                context.Refuse(S["Choose an option for {0}, such as a room.", context.Title]);

                return;
            }

            context.Details[BookingsConstants.Details.Occupancy] = occupancy.Id;
        }

        // Places offered from a date's waitlist come with the signed token of the offer's link, checked here once; the line
        // keeps the entry it books.
        if (context.PostedDetails.TryGetValue(BookingsConstants.Details.Offer, out var token) && !string.IsNullOrWhiteSpace(token))
        {
            var entry = await FindOfferAsync(token.Trim(), context.ContentItem.ContentItemId, cancellationToken);

            if (entry is null)
            {
                context.Refuse(S["The places offered to you on {0} aren't kept for you any more. Choose another date, or join the waitlist again.", context.Title]);

                return;
            }

            // Another date chosen than the one offered is booked like any other.
            if (string.Equals(entry.SlotKey, date, StringComparison.Ordinal))
            {
                context.Details[BookingsConstants.Details.Offer] = entry.ItemId;
            }
        }

        context.Details[BookingsConstants.Details.Date] = date;

        if (!string.IsNullOrEmpty(end))
        {
            context.Details[BookingsConstants.Details.End] = end;
        }
    }

    public async Task EvaluateAsync(CartLineEvaluateContext context, CancellationToken cancellationToken = default)
    {
        if (context.ContentItem?.TryGet<BookingPart>(out var part) != true)
        {
            return;
        }

        var keys = BookingSchedule.GetSlotKeys(part.Kind, context.GetDetail(BookingsConstants.Details.Date), context.GetDetail(BookingsConstants.Details.End));

        if (keys.Count == 0)
        {
            context.Problem ??= S["Choose a date for {0}.", context.Title];

            return;
        }

        // A time slot booked to repeat takes every one of its times, and is priced for all of them.
        var repeat = context.GetDetail(BookingsConstants.Details.Repeat);
        var series = !string.IsNullOrEmpty(repeat);

        if (series)
        {
            if (part.Kind != BookingKind.TimeSlot ||
                part.MaxOccurrences < 2 ||
                BookingSchedule.GetSeries(keys[0], repeat, part.MaxOccurrences, out var times) is not null)
            {
                context.Problem ??= S["{0} can't be booked to repeat like that any more. Choose the time again.", context.Title];

                return;
            }

            keys = times;
        }

        var occupancy = Find(part, context.GetDetail(BookingsConstants.Details.Occupancy));
        var people = Math.Max(1, occupancy?.People ?? 1);

        context.PeoplePerUnit = people;

        // Each date at its own price, a weekend night at the weekend price, or else the product's, as the price providers
        // leave it for the buyer.
        var slots = await _capacity.ListSlotsAsync(context.ContentItem.ContentItemId, keys, cancellationToken);
        var prices = await _pricing.GetPricesAsync(new BookingPriceRequest
        {
            ContentItem = context.ContentItem,
            Part = part,
            SlotKeys = keys,
            Slots = slots,
            Occupancy = occupancy,
            People = people,
            Currency = context.Price?.Currency ?? context.ProductPart?.Currency,
            ProductPrice = context.UnitPrice,
            Convert = context.ConvertAsync,
        }, cancellationToken);

        // An option's price change is once a booking, so once for each time of a series.
        var adjustment = occupancy is null ? 0m : await context.ConvertAsync(occupancy.PriceAdjustment, cancellationToken) * (series ? keys.Count : 1);

        context.UnitPrice = BookingSchedule.GetUnitPrice(part, people, prices, adjustment, context.Price?.Currency);

        // Only what's left on the fullest of its dates can be bought.
        var seats = BookingSchedule.GetSeatsPerUnit(part.Kind, people);
        var byKey = await _capacity.GetRemainingByKeyAsync(context.ContentItem.ContentItemId, part, keys, context.CartId, context.GetDetail(BookingsConstants.Details.Offer), cancellationToken);
        var remaining = byKey.Count == 0 ? 0 : byKey.Values.Min();

        context.MaxQuantity = Math.Min(context.MaxQuantity, remaining / seats);

        if (remaining < seats)
        {
            // A series names the times that are taken, so the buyer can move it or end it before them.
            var full = series ? keys.Where(key => byKey.GetValueOrDefault(key) < seats).ToList() : [];

            context.Problem ??= full.Count > 0
                ? S["{0} is fully booked on {1}. Choose another time, or end the series before then.", context.Title, string.Join(", ", full.Take(3).Select(DescribeTime)) + (full.Count > 3 ? "…" : string.Empty)]
                : remaining == 0
                    ? S["{0} is fully booked then. Choose another date.", context.Title]
                    : S["Only {0} places are left on {1} then.", remaining, context.Title];
        }

        context.Details.Add(new CartLineDetail(BookingsConstants.Details.Date, GetDateLabel(part.Kind), Describe(part.Kind, keys)));

        if (series)
        {
            context.Details.Add(new CartLineDetail(BookingsConstants.Details.Repeat, S["Repeats"], DescribeSeries(repeat, keys)));
        }

        if (occupancy is not null)
        {
            context.Details.Add(new CartLineDetail(BookingsConstants.Details.Occupancy, null, people > 1 ? S["{0} ({1} people)", occupancy.Label, people].Value : occupancy.Label));
        }
    }

    // The open offer a signed token names, for the product it was made for.
    private async Task<BookingWaitlistEntry> FindOfferAsync(string token, string contentItemId, CancellationToken cancellationToken)
    {
        if (_tokens is null || _waitlist is null ||
            _tokens.Unprotect(BookingsConstants.WaitlistOfferPurpose, token) is not { Length: > 0 } entryId ||
            await _waitlist.FindByIdAsync(entryId, cancellationToken) is not { Status: BookingWaitlistStatus.Offered } entry ||
            !string.Equals(entry.ContentItemId, contentItemId, StringComparison.Ordinal) ||
            entry.OfferExpiresUtc is not { } expires ||
            _clock is not null && expires <= _clock.UtcNow)
        {
            return null;
        }

        return entry;
    }

    // The rule a buyer asked a time slot to repeat by: the rule itself, or every how many weeks with how many times or the
    // last date. Nothing when it doesn't repeat.
    private (string Rule, LocalizedString Problem) ReadRepeat(IReadOnlyDictionary<string, string> posted, string title)
    {
        if (posted.TryGetValue(BookingsConstants.Details.Repeat, out var rule) && !string.IsNullOrWhiteSpace(rule))
        {
            return (rule.Trim(), null);
        }

        if (!posted.TryGetValue(BookingsConstants.Details.RepeatEvery, out var every) || string.IsNullOrWhiteSpace(every) || every.Trim() == "0")
        {
            return (null, null);
        }

        if (!int.TryParse(every.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var weeks) || weeks < 1 || weeks > BookingSchedule.MaxRepeatWeeks)
        {
            return (null, S["Choose how often {0} repeats.", title]);
        }

        posted.TryGetValue(BookingsConstants.Details.RepeatUntil, out var until);
        posted.TryGetValue(BookingsConstants.Details.RepeatTimes, out var times);

        if (!string.IsNullOrWhiteSpace(until))
        {
            return BookingSchedule.TryParseDate(until, out var last)
                ? (BookingSchedule.GetRepeatRule(weeks, null, last), null)
                : (null, S["Enter the last date {0} takes place on as a date.", title]);
        }

        return int.TryParse(times?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0
            ? (BookingSchedule.GetRepeatRule(weeks, count, null), null)
            : (null, S["Say how many times {0} takes place, or the last date it takes place on.", title]);
    }

    // "Every week, 10 times, until Tue 6 Apr 2027" or "Every 2 weeks, 5 times, until …", in the shopper's language.
    private string DescribeSeries(string repeat, IReadOnlyList<string> keys)
    {
        var weeks = BookingSchedule.TryParseRepeat(repeat, out var rule) ? rule.Interval : 1;
        var last = BookingSchedule.GetLocalStart(keys[^1]).Value.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture);

        return weeks == 1
            ? S["Every week, {0} times, until {1}", keys.Count, last].Value
            : S["Every {0} weeks, {1} times, until {2}", weeks, keys.Count, last].Value;
    }

    // "Tue 6 Apr 2027, 18:00", in the shopper's language.
    private static string DescribeTime(string key)
    {
        var culture = CultureInfo.CurrentCulture;

        return BookingSchedule.GetLocalStart(key) is { } start
            ? start.ToString("ddd d MMM yyyy", culture) + ", " + start.ToString("t", culture)
            : key;
    }

    internal static IReadOnlyList<BookingOccupancy> GetOccupancies(BookingPart part)
        => [.. (part?.Occupancies ?? []).Where(occupancy => !string.IsNullOrEmpty(occupancy.Id) && !string.IsNullOrWhiteSpace(occupancy.Label))];

    internal static BookingOccupancy Find(BookingPart part, string occupancyId)
    {
        var occupancies = GetOccupancies(part);

        return occupancies.FirstOrDefault(candidate => string.Equals(candidate.Id, occupancyId, StringComparison.Ordinal)) ??
            (occupancies.Count == 1 ? occupancies[0] : null);
    }

    private string GetDateLabel(BookingKind kind)
        => kind switch
        {
            BookingKind.Nightly => S["Stay"],
            BookingKind.TimeSlot => S["Time"],
            _ => S["Date"],
        };

    // "Tuesday, 1 December 2026", "1 Dec 2026 – 4 Dec 2026, 3 nights" or "1 Dec 2026, 09:00", in the shopper's language.
    private string Describe(BookingKind kind, IReadOnlyList<string> keys)
    {
        var culture = CultureInfo.CurrentCulture;
        var first = BookingSchedule.GetLocalStart(keys[0]).Value;

        return kind switch
        {
            BookingKind.Nightly => S["{0} – {1}, {2} nights", first.ToString("d MMM yyyy", culture), first.AddDays(keys.Count).ToString("d MMM yyyy", culture), keys.Count].Value,
            BookingKind.TimeSlot => first.ToString("ddd d MMM yyyy", culture) + ", " + first.ToString("t", culture),
            _ => first.ToString("D", culture),
        };
    }
}
