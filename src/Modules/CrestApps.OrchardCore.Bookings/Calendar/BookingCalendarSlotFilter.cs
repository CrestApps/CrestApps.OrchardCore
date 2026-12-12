using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;

namespace CrestApps.OrchardCore.Bookings.Calendar;

/// <summary>
/// Closes a product's dates and times that are busy on the calendar its booking settings block it with, such as a room's
/// calendar: a time slot is closed when anything busy overlaps it, and a date or night when anything busy falls on that day.
/// A time slot is also closed when the resource calendar the product reserves, such as a field's, is full then: as many busy
/// events overlap it as the resource can take at once.
/// </summary>
public sealed class BookingCalendarSlotFilter : IBookingSlotFilter
{
    private readonly ICalendarAvailabilityService _availabilityService;
    private readonly ICalendarService _calendarService;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookingCalendarSlotFilter"/> class.
    /// </summary>
    /// <param name="availabilityService">The calendar availability service.</param>
    /// <param name="calendarService">The calendar service.</param>
    public BookingCalendarSlotFilter(ICalendarAvailabilityService availabilityService, ICalendarService calendarService)
    {
        _availabilityService = availabilityService;
        _calendarService = calendarService;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<string>> GetClosedSlotKeysAsync(string contentItemId, BookingPart part, IReadOnlyList<string> slotKeys, TimeZoneInfo timeZone, CancellationToken cancellationToken = default)
    {
        if (part is null || slotKeys is not { Count: > 0 })
        {
            return [];
        }

        var closed = new HashSet<string>(StringComparer.Ordinal);

        closed.UnionWith(await GetBlockedKeysAsync(part, slotKeys, timeZone, cancellationToken));
        closed.UnionWith(await GetResourceFullKeysAsync(part, slotKeys, timeZone, cancellationToken));

        return closed;
    }

    /// <summary>
    /// Returns the most busy intervals that overlap one another within a window.
    /// </summary>
    /// <param name="busy">The busy intervals.</param>
    /// <param name="startUtc">When the window starts.</param>
    /// <param name="endUtc">When the window ends.</param>
    /// <returns>The peak.</returns>
    internal static int GetPeak(IEnumerable<CalendarBusyInterval> busy, DateTime startUtc, DateTime endUtc)
    {
        var overlapping = busy.Where(interval => interval.StartUtc < endUtc && interval.EndUtc > startUtc).ToList();
        var peak = 0;

        // The count only goes up where an interval starts, or at the window's start.
        foreach (var interval in overlapping)
        {
            var at = interval.StartUtc > startUtc ? interval.StartUtc : startUtc;

            peak = Math.Max(peak, overlapping.Count(other => other.StartUtc <= at && other.EndUtc > at));
        }

        return peak;
    }

    private async Task<IReadOnlyCollection<string>> GetBlockedKeysAsync(BookingPart part, IReadOnlyList<string> slotKeys, TimeZoneInfo timeZone, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(part.BlockingCalendarId))
        {
            return [];
        }

        var windows = new List<(string Key, DateTime StartUtc, DateTime EndUtc)>();

        foreach (var key in slotKeys)
        {
            if (BookingSchedule.GetLocalStart(key) is not { } localStart)
            {
                continue;
            }

            // A time key holds a time slot; a date key holds a whole day.
            var hasTime = BookingSchedule.TryParseTime(key, out _);
            var localEnd = hasTime ? localStart.AddMinutes(Math.Max(1, part.SlotMinutes)) : localStart.AddDays(1);

            windows.Add((key, ToUtc(localStart, timeZone), ToUtc(localEnd, timeZone)));
        }

        if (windows.Count == 0)
        {
            return [];
        }

        var busy = await _availabilityService.GetBusyAsync(new CalendarBusyQuery
        {
            CalendarIds = [part.BlockingCalendarId],
            FromUtc = windows.Min(window => window.StartUtc),
            ToUtc = windows.Max(window => window.EndUtc),
            IncludeTentative = true,
            IncludeBusyTimeSources = false,
        }, cancellationToken);

        if (busy.Count == 0)
        {
            return [];
        }

        return windows
            .Where(window => busy.Any(interval => interval.StartUtc < window.EndUtc && interval.EndUtc > window.StartUtc))
            .Select(window => window.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    // The time slots the product's resource calendar can't take another booking in. The resource's own overlap check, run
    // under its lock when the time is held, is what refuses a booking; this shows those times as full beforehand.
    private async Task<IReadOnlyCollection<string>> GetResourceFullKeysAsync(BookingPart part, IReadOnlyList<string> slotKeys, TimeZoneInfo timeZone, CancellationToken cancellationToken)
    {
        if (part.Kind != BookingKind.TimeSlot || string.IsNullOrWhiteSpace(part.ResourceCalendarId))
        {
            return [];
        }

        var resource = await _calendarService.FindByIdAsync(part.ResourceCalendarId.Trim(), cancellationToken);

        // A resource that lets events overlap refuses nothing.
        if (resource is null || resource.ConflictPolicy != CalendarConflictPolicy.LimitConcurrent)
        {
            return [];
        }

        var windows = new List<(string Key, DateTime StartUtc, DateTime EndUtc)>();

        foreach (var key in slotKeys)
        {
            if (!BookingSchedule.TryParseTime(key, out _) || BookingSchedule.GetLocalStart(key) is not { } localStart)
            {
                continue;
            }

            windows.Add((key, ToUtc(localStart, timeZone), ToUtc(localStart.AddMinutes(Math.Max(1, part.SlotMinutes)), timeZone)));
        }

        if (windows.Count == 0)
        {
            return [];
        }

        var busy = await _availabilityService.GetBusyAsync(new CalendarBusyQuery
        {
            CalendarIds = [resource.ItemId],
            FromUtc = windows.Min(window => window.StartUtc),
            ToUtc = windows.Max(window => window.EndUtc),
            IncludeTentative = true,
            IncludeBusyTimeSources = false,
        }, cancellationToken);

        if (busy.Count == 0)
        {
            return [];
        }

        var capacity = Math.Max(1, resource.Capacity);

        return windows
            .Where(window => GetPeak(busy, window.StartUtc, window.EndUtc) >= capacity)
            .Select(window => window.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static DateTime ToUtc(DateTime local, TimeZoneInfo timeZone)
    {
        return CalendarTime.ToUtc(local, timeZone);
    }
}
