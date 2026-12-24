using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Locking;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Bookings.Calendar;

/// <summary>
/// Keeps a calendar event for every booking on the Bookings calendar: tentative while held or requested, confirmed once
/// booked, moved when the booking moves, and cancelled when the booking is canceled or its hold runs out. The events belong to
/// Bookings, so they can't be changed in the calendar. A time slot whose product reserves a resource calendar, such as a
/// field's, invites that resource: its event is made when the time is held, under the resource calendar's lock, and the
/// calendar's overlap check refuses the booking when the resource is already taken.
/// </summary>
public sealed class BookingCalendarHandler : IBookingHandler, IBookingReservationHandler
{
    /// <summary>
    /// The source of the calendar and the calendar events this feature creates.
    /// </summary>
    public const string Source = "Bookings";

    /// <summary>
    /// The calendar type of the Bookings calendar.
    /// </summary>
    public const string CalendarType = "Bookings";

    /// <summary>
    /// The event type of a booking's calendar event.
    /// </summary>
    public const string EventType = "Booking";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private static readonly CalendarChangeOptions _changeOptions = new()
    {
        Actor = Source,
        SkipConflictCheck = true,
        SendInvitations = false,
    };

    // A reservation is checked against the resource's overlap limit, under the calendar locks this handler takes itself.
    private static readonly CalendarChangeOptions _reserveOptions = new()
    {
        Actor = Source,
        CalendarLocksHeld = true,
        SendInvitations = false,
    };

    private readonly ICalendarService _calendarService;
    private readonly ICalendarEventManager _eventManager;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;

    private Calendars.Models.Calendar _calendar;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookingCalendarHandler"/> class.
    /// </summary>
    /// <param name="calendarService">The calendar service.</param>
    /// <param name="eventManager">The calendar event manager.</param>
    /// <param name="distributedLock">The distributed lock.</param>
    /// <param name="session">The session.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BookingCalendarHandler(
        ICalendarService calendarService,
        ICalendarEventManager eventManager,
        IDistributedLock distributedLock,
        ISession session,
        IStringLocalizer<BookingCalendarHandler> stringLocalizer)
    {
        _calendarService = calendarService;
        _eventManager = eventManager;
        _distributedLock = distributedLock;
        _session = session;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<string> ReserveAsync(Booking booking, BookingPart part, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        if (string.IsNullOrEmpty(booking.ResourceCalendarId) || string.IsNullOrEmpty(booking.ItemId) || booking.StartsUtc == default)
        {
            return null;
        }

        var calendar = await GetCalendarAsync();

        if (calendar is null)
        {
            return S["The 'Bookings' calendar couldn't be created."];
        }

        // The resource's lock is the one the calendar takes for its own events, so a booking and an event added to the
        // resource in the calendar can't take the same time. The Bookings calendar is locked too when it limits overlaps.
        var lockKeys = new List<string> { CalendarLockKeys.Calendar(booking.ResourceCalendarId) };

        if (calendar.ConflictPolicy == CalendarConflictPolicy.LimitConcurrent)
        {
            lockKeys.Add(CalendarLockKeys.Calendar(calendar.ItemId));
        }

        var locker = await _distributedLock.LockAllAsync(lockKeys, _lockTimeout, _lockExpiration);

        if (locker is null)
        {
            return S["The resource is being booked by someone else. Try again in a moment."];
        }

        await using (locker)
        {
            var events = await _eventManager.FindBySourceAsync(Source, booking.ItemId, cancellationToken);
            var existing = events.Count > 0 ? events[0] : null;

            // A booking paid after its hold ran out is reserved again while it is still expired; it is confirmed right after.
            var status = booking.Status == BookingStatus.Confirmed ? CalendarEventStatus.Confirmed : CalendarEventStatus.Tentative;
            var endUtc = GetEndUtc(booking);
            var title = GetTitle(booking);
            var resourceName = await GetResourceNameAsync(booking, cancellationToken);
            CalendarResult<CalendarEvent> result;

            if (existing is null)
            {
                var calendarEvent = await NewEventAsync(calendar, booking, cancellationToken);

                Apply(calendarEvent, booking, title, status, endUtc, resourceName);
                result = await _eventManager.CreateAsync(calendarEvent, _reserveOptions, cancellationToken);
            }
            else
            {
                result = await _eventManager.UpdateAsync(existing, target => Apply(target, booking, title, status, endUtc, resourceName), _reserveOptions, cancellationToken);
            }

            if (!result.Succeeded)
            {
                return string.Join(" ", result.Errors.Select(error => error.Message));
            }

            // Written before the lock is let go, so the next booking of the resource sees this one.
            await _session.FlushAsync(cancellationToken);
        }

        return null;
    }

    /// <inheritdoc />
    public Task CancelAsync(Booking booking, CancellationToken cancellationToken = default)
    {
        return DeletingAsync(booking, cancellationToken);
    }

    /// <inheritdoc />
    public Task SavingAsync(BookingSavingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return SyncAsync(context.Booking);
    }

    /// <inheritdoc />
    public async Task DeletingAsync(Booking booking, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        if (string.IsNullOrEmpty(booking.ItemId))
        {
            return;
        }

        foreach (var calendarEvent in await _eventManager.FindBySourceAsync(Source, booking.ItemId, cancellationToken))
        {
            await _eventManager.DeleteAsync(calendarEvent, _changeOptions, cancellationToken);
        }
    }

    /// <summary>
    /// Creates, moves or cancels a booking's calendar event so it matches the booking.
    /// </summary>
    /// <param name="booking">The booking.</param>
    /// <returns>Whether an event was created or changed.</returns>
    public async Task<bool> SyncAsync(Booking booking)
    {
        ArgumentNullException.ThrowIfNull(booking);

        if (string.IsNullOrEmpty(booking.ItemId) || booking.StartsUtc == default)
        {
            return false;
        }

        var events = await _eventManager.FindBySourceAsync(Source, booking.ItemId);
        var existing = events.Count > 0 ? events[0] : null;
        var cancelled = booking.Status is BookingStatus.Canceled or BookingStatus.Expired;

        if (existing is null && cancelled)
        {
            return false;
        }

        var status = GetStatus(booking.Status);
        var endUtc = GetEndUtc(booking);
        var title = GetTitle(booking);

        if (existing is null)
        {
            var calendar = await GetCalendarAsync();

            if (calendar is null)
            {
                return false;
            }

            var calendarEvent = await NewEventAsync(calendar, booking);

            Apply(calendarEvent, booking, title, status, endUtc, await GetResourceNameAsync(booking));

            return (await _eventManager.CreateAsync(calendarEvent, _changeOptions)).Succeeded;
        }

        if (cancelled)
        {
            return existing.Status != CalendarEventStatus.Cancelled && (await _eventManager.CancelAsync(existing, _changeOptions)).Succeeded;
        }

        if (existing.Status == status && existing.StartUtc == booking.StartsUtc && existing.EndUtc == endUtc && existing.Title == title && InvitesResource(existing, booking))
        {
            return false;
        }

        var resourceName = InvitesResource(existing, booking) ? null : await GetResourceNameAsync(booking);

        return (await _eventManager.UpdateAsync(existing, target => Apply(target, booking, title, status, endUtc, resourceName), _changeOptions)).Succeeded;
    }

    /// <summary>
    /// Finds the Bookings calendar, without creating it.
    /// </summary>
    /// <returns>The calendar, or <see langword="null"/> when no booking was put on it yet.</returns>
    public async Task<Calendars.Models.Calendar> FindCalendarAsync()
    {
        return _calendar ??= await _calendarService.FindBySourceAsync(Source, Source);
    }

    /// <summary>
    /// Gets the Bookings calendar, creating it the first time.
    /// </summary>
    /// <returns>The calendar, or <see langword="null"/> when it can't be created.</returns>
    public async Task<Calendars.Models.Calendar> GetCalendarAsync()
    {
        if (await FindCalendarAsync() is { } existing)
        {
            return existing;
        }

        var calendar = await _calendarService.NewAsync(CalendarType);

        if (calendar is null)
        {
            return null;
        }

        calendar.Name = S["Bookings"];
        calendar.Source = Source;
        calendar.SourceId = Source;

        var result = await _calendarService.CreateAsync(calendar, new CalendarChangeOptions { Actor = Source });

        _calendar = result.Succeeded ? result.Value : null;

        return _calendar;
    }

    private static CalendarEventStatus GetStatus(BookingStatus status)
    {
        return status switch
        {
            BookingStatus.Held or BookingStatus.Requested => CalendarEventStatus.Tentative,
            BookingStatus.Canceled or BookingStatus.Expired => CalendarEventStatus.Cancelled,
            _ => CalendarEventStatus.Confirmed,
        };
    }

    private async Task<CalendarEvent> NewEventAsync(Calendars.Models.Calendar calendar, Booking booking, CancellationToken cancellationToken = default)
    {
        var calendarEvent = await _eventManager.NewAsync(calendar, EventType, cancellationToken: cancellationToken);

        calendarEvent.Source = Source;
        calendarEvent.SourceId = booking.ItemId;
        calendarEvent.Editable = false;

        return calendarEvent;
    }

    private static DateTime GetEndUtc(Booking booking)
    {
        return booking.EndsUtc is { } ends && ends > booking.StartsUtc ? ends : booking.StartsUtc.AddHours(1);
    }

    private static string GetTitle(Booking booking)
    {
        return string.IsNullOrWhiteSpace(booking.CustomerName) ? booking.Title : $"{booking.Title}: {booking.CustomerName}";
    }

    private static bool InvitesResource(CalendarEvent calendarEvent, Booking booking)
    {
        return string.IsNullOrEmpty(booking.ResourceCalendarId) ||
            calendarEvent.Attendees.Any(attendee => attendee.ResourceCalendarId == booking.ResourceCalendarId);
    }

    private async Task<string> GetResourceNameAsync(Booking booking, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(booking.ResourceCalendarId))
        {
            return null;
        }

        return (await _calendarService.FindByIdAsync(booking.ResourceCalendarId, cancellationToken))?.Name;
    }

    private static void Apply(CalendarEvent target, Booking booking, string title, CalendarEventStatus status, DateTime endUtc, string resourceName)
    {
        target.Title = title;
        target.AllDay = false;
        target.Start = CalendarTime.ToLocal(booking.StartsUtc, target.TimeZoneId);
        target.End = CalendarTime.ToLocal(endUtc, target.TimeZoneId);
        target.Status = status;
        target.Transparency = CalendarTransparency.Busy;
        target.Description = string.IsNullOrEmpty(booking.OrderNumber) ? null : booking.OrderNumber;

        if (!string.IsNullOrWhiteSpace(booking.CustomerEmail) &&
            !target.Attendees.Any(attendee => string.Equals(attendee.Email, booking.CustomerEmail, StringComparison.OrdinalIgnoreCase)))
        {
            target.Attendees.Add(new CalendarAttendee
            {
                Email = booking.CustomerEmail,
                Name = booking.CustomerName,
                Role = CalendarAttendeeRole.Required,
                Response = CalendarAttendeeResponse.Accepted,
            });
        }

        // The resource the booking reserves, such as a field: the calendar counts the event against the resource's limit.
        if (!InvitesResource(target, booking))
        {
            target.Attendees.Add(new CalendarAttendee
            {
                ResourceCalendarId = booking.ResourceCalendarId,
                Name = resourceName,
                Role = CalendarAttendeeRole.Resource,
                Response = CalendarAttendeeResponse.Accepted,
            });
        }
    }
}
