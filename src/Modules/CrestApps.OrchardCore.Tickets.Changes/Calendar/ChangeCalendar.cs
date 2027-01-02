using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Changes.Calendar;

/// <summary>
/// The change calendar: one calendar of the Changes type, which this feature creates, with an event for each change
/// that is planned or under way in its planned window. The events are free time, so changes never refuse each other;
/// the overlap check warns about changes on the same configuration items instead. Kept in step after every move and
/// every save of a change.
/// </summary>
public sealed class ChangeCalendar : IChangeObserver, ITicketObserver
{
    private static readonly CalendarChangeOptions _options = new()
    {
        Actor = TicketsCmdbConstants.Changes.CalendarSource,
        SkipConflictCheck = true,
        SendInvitations = false,
    };

    private readonly ICalendarService _calendars;
    private readonly ICalendarEventManager _events;

    private Calendars.Models.Calendar _calendar;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeCalendar"/> class.
    /// </summary>
    /// <param name="calendars">The calendar service.</param>
    /// <param name="events">The calendar event manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeCalendar(ICalendarService calendars, ICalendarEventManager events, IStringLocalizer<ChangeCalendar> stringLocalizer)
    {
        _calendars = calendars;
        _events = events;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the change calendar, creating it the first time.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The calendar, or <see langword="null"/> when it can't be created.</returns>
    public async Task<Calendars.Models.Calendar> GetCalendarAsync(CancellationToken cancellationToken = default)
    {
        if (_calendar is not null)
        {
            return _calendar;
        }

        if (await _calendars.FindBySourceAsync(TicketsCmdbConstants.Changes.CalendarSource, TicketsCmdbConstants.Changes.CalendarSourceId, cancellationToken) is { } existing)
        {
            return _calendar = existing;
        }

        var calendar = await _calendars.NewAsync(TicketsCmdbConstants.Changes.CalendarType, cancellationToken);

        if (calendar is null)
        {
            return null;
        }

        calendar.Name = S["Change calendar"];
        calendar.Source = TicketsCmdbConstants.Changes.CalendarSource;
        calendar.SourceId = TicketsCmdbConstants.Changes.CalendarSourceId;

        var result = await _calendars.CreateAsync(calendar, _options, cancellationToken);

        return _calendar = result.Succeeded ? result.Value : null;
    }

    /// <summary>
    /// Puts a change on the calendar in its planned window, moves it, or takes it off when it isn't planned or under way.
    /// </summary>
    /// <param name="ticket">The change's ticket.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task SyncAsync(ContentItem ticket, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        if (!ticket.TryGet<ChangePart>(out var change))
        {
            return;
        }

        var existing = (await _events.FindBySourceAsync(TicketsCmdbConstants.Changes.CalendarSource, ticket.ContentItemId, cancellationToken))
            .FirstOrDefault(calendarEvent => calendarEvent.Status != CalendarEventStatus.Cancelled);
        var planned = !change.IsTemplate
            && ChangeStateMachine.IsActive(change.State)
            && change.PlannedStartUtc is { } start
            && change.PlannedEndUtc is { } end
            && end > start;

        if (!planned)
        {
            if (existing is not null)
            {
                await _events.CancelAsync(existing, _options, cancellationToken);
            }

            return;
        }

        var title = $"{ticket.GetOrCreate<TicketPart>().Number} {ticket.DisplayText} ({change.State})".Trim();

        if (existing is null)
        {
            if (await GetCalendarAsync(cancellationToken) is not { } calendar)
            {
                return;
            }

            var calendarEvent = await _events.NewAsync(calendar, TicketsCmdbConstants.Changes.CalendarEventType, cancellationToken: cancellationToken);

            calendarEvent.Source = TicketsCmdbConstants.Changes.CalendarSource;
            calendarEvent.SourceId = ticket.ContentItemId;
            calendarEvent.Editable = false;
            Apply(calendarEvent, title, change);

            await _events.CreateAsync(calendarEvent, _options, cancellationToken);

            return;
        }

        await _events.UpdateAsync(existing, target => Apply(target, title, change), _options, cancellationToken);
    }

    /// <inheritdoc/>
    public Task StateChangedAsync(ContentItem ticket, ChangeState from, ChangeState to, CancellationToken cancellationToken = default)
        => SyncAsync(ticket, cancellationToken);

    /// <inheritdoc/>
    public Task CreatedAsync(ContentItem ticket, CancellationToken cancellationToken = default)
        => SyncAsync(ticket, cancellationToken);

    /// <inheritdoc/>
    public Task UpdatedAsync(ContentItem ticket, IReadOnlyList<TimelineFieldChange> changes, CancellationToken cancellationToken = default)
        => SyncAsync(ticket, cancellationToken);

    private static void Apply(CalendarEvent target, string title, ChangePart change)
    {
        target.Title = title;
        target.AllDay = false;
        target.Start = CalendarTime.ToLocal(change.PlannedStartUtc.Value, target.TimeZoneId);
        target.End = CalendarTime.ToLocal(change.PlannedEndUtc.Value, target.TimeZoneId);
        target.Status = CalendarEventStatus.Confirmed;
        target.Transparency = CalendarTransparency.Free;
        target.Description = change.Reason;
    }
}
