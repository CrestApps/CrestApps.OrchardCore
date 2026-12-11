using CrestApps.OrchardCore.Bookings.Models;
using Microsoft.AspNetCore.Routing;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Finds the published bookable products with room for a number of people on the dates a shopper picks: the first
/// departure in the range, a stay of the range's nights, or the first free time on the first day. The storefront's
/// booking search page and the <c>findBookingAvailability</c> AI tool both use it.
/// </summary>
public sealed class BookingAvailabilitySearch
{
    /// <summary>
    /// The most products a search returns.
    /// </summary>
    public const int MaxResults = 50;

    /// <summary>
    /// The most people a search is for.
    /// </summary>
    public const int MaxPeople = 50;

    private const int MaxProducts = 500;

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IContentManager _contentManager;
    private readonly BookingCapacityService _capacity;
    private readonly IBookingSlotStore _slots;
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookingAvailabilitySearch"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="capacity">The booking capacity service.</param>
    /// <param name="slots">The booking slot store.</param>
    /// <param name="session">The session.</param>
    public BookingAvailabilitySearch(
        IContentDefinitionManager contentDefinitionManager,
        IContentManager contentManager,
        BookingCapacityService capacity,
        IBookingSlotStore slots,
        ISession session)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _contentManager = contentManager;
        _capacity = capacity;
        _slots = slots;
        _session = session;
    }

    /// <summary>
    /// Finds the products with room, in the order of their first date.
    /// </summary>
    /// <param name="from">The first day, in the store's time zone.</param>
    /// <param name="to">The day after the last one (a stay's check-out); a day after <paramref name="from"/> when it is not later.</param>
    /// <param name="people">How many people; kept between 1 and <see cref="MaxPeople"/>.</param>
    /// <param name="cancellationToken">A token to cancel the search.</param>
    /// <returns>The products with room.</returns>
    public async Task<IReadOnlyList<BookingAvailability>> SearchAsync(DateOnly from, DateOnly to, int people, CancellationToken cancellationToken = default)
    {
        people = Math.Clamp(people, 1, MaxPeople);
        to = to > from ? to : from.AddDays(1);

        var results = new List<BookingAvailability>();
        var timeZone = await _capacity.GetTimeZoneAsync();
        var types = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.HasPart(nameof(BookingPart)))
            .Select(type => type.Name)
            .ToArray();

        if (types.Length == 0)
        {
            return results;
        }

        var items = await _session.Query<ContentItem, ContentItemIndex>(index => index.Published && index.ContentType.IsIn(types)).Take(MaxProducts).ListAsync(cancellationToken);

        foreach (var item in items)
        {
            if (results.Count >= MaxResults || !item.TryGet<BookingPart>(out var part))
            {
                continue;
            }

            var (key, end, remaining) = await FindAsync(item, part, from, to, people, timeZone);

            if (key is null)
            {
                continue;
            }

            var metadata = await _contentManager.PopulateAspectAsync<ContentItemMetadata>(item);
            var values = metadata.DisplayRouteValues is null ? null : new RouteValueDictionary(metadata.DisplayRouteValues) { ["date"] = key };

            if (values is not null && end is not null)
            {
                values["end"] = end;
            }

            results.Add(new BookingAvailability(item, part, key, end, remaining, BookingSchedule.GetLocalStart(key).Value, values));
        }

        return [.. results.OrderBy(result => result.Date, StringComparer.Ordinal)];
    }

    // The first date in the range with room for the people: a departure, a stay of the range's nights, or a time on the
    // first day.
    private async Task<(string Key, string End, int Remaining)> FindAsync(ContentItem item, BookingPart part, DateOnly from, DateOnly to, int people, TimeZoneInfo timeZone)
    {
        var occupancy = BookingCartLineHandler.GetOccupancies(part).OrderByDescending(candidate => candidate.People).FirstOrDefault();
        var needed = part.Kind == BookingKind.Departure ? people : 1;
        var localNow = await _capacity.GetLocalNowAsync();

        switch (part.Kind)
        {
            case BookingKind.Departure:
                var departures = await _slots.ListAsync(item.ContentItemId, BookingSchedule.GetStartUtc(BookingSchedule.ToKey(from), timeZone).Value, BookingSchedule.GetStartUtc(BookingSchedule.ToKey(to.AddDays(1)), timeZone).Value);
                var open = departures.FirstOrDefault(slot => !slot.Closed && slot.Remaining >= needed && DateOnly.FromDateTime(BookingSchedule.GetLocalStart(slot.SlotKey) ?? DateTime.MinValue) >= DateOnly.FromDateTime(localNow));

                return open is null ? (null, null, 0) : (open.SlotKey, null, open.Remaining);

            case BookingKind.Nightly:
                var checkIn = BookingSchedule.ToKey(from);
                var checkOut = BookingSchedule.ToKey(to);

                if (BookingSchedule.Check(part, checkIn, checkOut, localNow) is not null)
                {
                    return (null, null, 0);
                }

                // Rooms enough for the people, each holding the most an option does.
                var rooms = (int)Math.Ceiling(people / (double)Math.Max(1, occupancy?.People ?? 1));
                var left = await _capacity.GetRemainingAsync(item.ContentItemId, part, BookingSchedule.GetSlotKeys(part.Kind, checkIn, checkOut), cartId: null);

                return left >= rooms ? (checkIn, checkOut, left) : (null, null, 0);

            default:
                foreach (var time in BookingSchedule.GetTimes(part, from).Where(time => time > localNow))
                {
                    var key = BookingSchedule.ToKey(time);

                    // Only times the product's rules offer, such as within how far ahead it books.
                    if (BookingSchedule.Check(part, key, null, localNow) is not null)
                    {
                        continue;
                    }

                    var free = await _capacity.GetRemainingAsync(item.ContentItemId, part, [key], cartId: null);

                    if (free >= needed)
                    {
                        return (key, null, free);
                    }
                }

                return (null, null, 0);
        }
    }
}
