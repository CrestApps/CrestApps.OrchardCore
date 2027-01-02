using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars.AI;

/// <summary>
/// Says which event a call adds, changes or answers, when it is and who is invited, before a person allows it.
/// </summary>
internal sealed class CalendarCallDescriber : IAIToolCallDescriber
{
    private readonly ICalendarService _calendars;
    private readonly CalendarEventEditor _editor;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CalendarCallDescriber"/> class.
    /// </summary>
    /// <param name="calendars">The calendars.</param>
    /// <param name="editor">What the user may see and change.</param>
    /// <param name="localClock">The user's clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CalendarCallDescriber(
        ICalendarService calendars,
        CalendarEventEditor editor,
        ILocalClock localClock,
        IStringLocalizer<CalendarCallDescriber> stringLocalizer)
    {
        _calendars = calendars;
        _editor = editor;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        // The access rule only asks for the calendars' permission, so what the user may not read is not named here.
        if (AIToolCallerPrincipal.GetSignedIn(arguments.Services) is not { } user)
        {
            return null;
        }

        if (toolName == CreateCalendarEventTool.ToolName)
        {
            return await DescribeNewAsync(user, arguments, cancellationToken);
        }

        var (calendarEvent, calendar) = await GetCalendarEventTool.LoadAsync(arguments.Services, CalendarAIToolBase.ReadText(arguments, "eventId"), cancellationToken);

        if (calendarEvent is null || !await _editor.CanReadAsync(user, calendarEvent, calendar))
        {
            return S["This will be refused: no event the user can see has the id given."];
        }

        if (toolName == RespondToCalendarEventTool.ToolName)
        {
            return CalendarAIToolBase.ReadText(arguments, "response")?.ToLowerInvariant() switch
            {
                "accepted" => S["Accept the invitation to {0}.", await NameOfAsync(calendarEvent, null)],
                "tentative" => S["Answer 'maybe' to the invitation to {0}.", await NameOfAsync(calendarEvent, null)],
                "declined" => S["Decline the invitation to {0}.", await NameOfAsync(calendarEvent, null)],
                _ => null,
            };
        }

        var occurrence = DateTimeOffset.TryParse(CalendarAIToolBase.ReadText(arguments, "occurrenceStart"), CultureInfo.InvariantCulture, out var start) ? start.UtcDateTime : (DateTime?)null;
        var name = await NameOfAsync(calendarEvent, occurrence);

        if (!await _editor.CanChangeAsync(user, calendarEvent, calendar))
        {
            return S["This will be refused: the user can't change {0}.", name];
        }

        return toolName switch
        {
            MoveCalendarEventTool.ToolName => await DescribeMoveAsync(arguments, calendarEvent, name),
            CancelCalendarEventTool.ToolName when calendarEvent.Recurrence is not null && occurrence is null => S["Cancel every occurrence of {0}.", name] + Invited(calendarEvent),
            CancelCalendarEventTool.ToolName => S["Cancel {0}.", name] + Invited(calendarEvent),
            DeleteCalendarEventTool.ToolName when calendarEvent.Recurrence is not null => S["Delete {0} with every occurrence. This can't be undone.", name] + Invited(calendarEvent),
            DeleteCalendarEventTool.ToolName => S["Delete {0}. This can't be undone.", name] + Invited(calendarEvent),
            UpdateCalendarEventTool.ToolName => DescribeChange(arguments, calendarEvent, name, occurrence),
            _ => null,
        };
    }

    private async Task<string> DescribeNewAsync(ClaimsPrincipal user, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var calendarId = CalendarAIToolBase.ReadText(arguments, "calendarId");
        var calendar = calendarId is null ? null : await _calendars.FindByIdAsync(calendarId, cancellationToken);

        if (calendarId is not null && (calendar is null || !await _editor.CanAddAsync(user, calendar)))
        {
            return S["This will be refused: the user can't add events to that calendar."];
        }

        var planned = new CalendarEvent
        {
            TimeZoneId = calendar?.TimeZoneId ?? (await _localClock.GetLocalTimeZoneAsync()).TimeZoneId,
        };
        var errors = new List<string>();

        CalendarEventInputApplier.Apply(new CalendarEventInput
        {
            Title = CalendarAIToolBase.ReadText(arguments, "title"),
            Start = CalendarAIToolBase.ReadText(arguments, "start"),
            End = CalendarAIToolBase.ReadText(arguments, "end"),
            Attendees = CalendarAIToolBase.ReadTexts(arguments, "attendees"),
        }, planned, errors);

        if (errors.Count > 0 || planned.Title is null || planned.Start == default)
        {
            return null;
        }

        var when = await TimeOfAsync(planned, ToUtc(planned), ToUtc(planned, end: true));

        return calendar is null
            ? S["Add '{0}' to the user's own calendar: {1}.", planned.Title, when] + Invited(planned)
            : S["Add '{0}' to the calendar '{1}': {2}.", planned.Title, calendar.Name, when] + Invited(planned);
    }

    private async Task<string> DescribeMoveAsync(AIFunctionArguments arguments, CalendarEvent calendarEvent, string name)
    {
        var moved = new CalendarEvent
        {
            TimeZoneId = calendarEvent.TimeZoneId,
            AllDay = calendarEvent.AllDay,
            Start = calendarEvent.Start,
            End = calendarEvent.End,
        };
        var errors = new List<string>();

        CalendarEventInputApplier.Apply(new CalendarEventInput
        {
            Start = CalendarAIToolBase.ReadText(arguments, "start"),
            End = CalendarAIToolBase.ReadText(arguments, "end"),
        }, moved, errors);

        return errors.Count > 0
            ? null
            : S["Move {0} to {1}.", name, await TimeOfAsync(moved, ToUtc(moved), ToUtc(moved, end: true))] + Invited(calendarEvent);
    }

    private string DescribeChange(AIFunctionArguments arguments, CalendarEvent calendarEvent, string name, DateTime? occurrence)
    {
        // The names of what changes; the values are in the details of the call.
        string[] fixedFields = ["eventId", "occurrenceStart", "scope"];
        var fields = arguments
            .Where(argument => argument.Value is not null && !fixedFields.Contains(argument.Key, StringComparer.Ordinal))
            .Select(argument => NameOfField(argument.Key))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (fields.Count == 0)
        {
            return null;
        }

        var what = string.Join(", ", fields);

        if (occurrence is null)
        {
            return S["Change {0}: {1}.", name, what] + Invited(calendarEvent);
        }

        return CalendarAIToolBase.ReadText(arguments, "scope")?.ToLowerInvariant() switch
        {
            "alloccurrences" => S["Change every occurrence of {0}: {1}.", name, what] + Invited(calendarEvent),
            "thisandfollowing" => S["Change {0} and the ones after it: {1}.", name, what] + Invited(calendarEvent),
            _ => S["Change {0}, this time only: {1}.", name, what] + Invited(calendarEvent),
        };
    }

    private string NameOfField(string argument)
        => argument switch
        {
            "title" => S["the title"],
            "start" or "end" or "allDay" or "timeZoneId" => S["the time"],
            "location" => S["the location"],
            "description" => S["the description"],
            "status" => S["the status"],
            "recurrence" => S["how it repeats"],
            "reminderMinutes" => S["the reminder"],
            "attendeeUserIds" or "guestEmails" => S["who is invited"],
            "resourceCalendarIds" => S["the rooms"],
            _ => S["other settings"],
        };

    private async Task<string> NameOfAsync(CalendarEvent calendarEvent, DateTime? occurrenceUtc)
    {
        var start = occurrenceUtc ?? calendarEvent.StartUtc;

        return S["'{0}' on {1}", calendarEvent.Title, await TimeOfAsync(calendarEvent, start, start + (calendarEvent.EndUtc - calendarEvent.StartUtc))];
    }

    private async Task<string> TimeOfAsync(CalendarEvent calendarEvent, DateTime startUtc, DateTime endUtc)
    {
        // An event of whole days has dates of its own, in no time zone.
        if (calendarEvent.AllDay)
        {
            var first = CalendarTime.ToLocal(startUtc, calendarEvent.TimeZoneId);
            var last = CalendarTime.ToLocal(endUtc, calendarEvent.TimeZoneId).AddDays(-1);

            return last.Date <= first.Date
                ? first.ToString("d", CultureInfo.CurrentCulture)
                : first.ToString("d", CultureInfo.CurrentCulture) + "–" + last.ToString("d", CultureInfo.CurrentCulture);
        }

        var start = await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(startUtc, DateTimeKind.Utc));
        var end = await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(endUtc, DateTimeKind.Utc));

        return start.ToString("g", CultureInfo.CurrentCulture) + "–" + end.ToString(start.Date == end.Date ? "t" : "g", CultureInfo.CurrentCulture);
    }

    private string Invited(CalendarEvent calendarEvent)
    {
        var invited = (calendarEvent.Attendees ?? [])
            .Where(attendee => attendee.ResourceCalendarId is null && attendee.Role != CalendarAttendeeRole.Organizer)
            .Select(attendee => attendee.Name ?? attendee.Email ?? attendee.UserId)
            .Where(name => !string.IsNullOrEmpty(name))
            .ToList();

        return invited.Count == 0
            ? null
            : " " + S["Invited: {0}.", AIToolCallText.Names(invited)];
    }

    private static DateTime ToUtc(CalendarEvent calendarEvent, bool end = false)
        => CalendarTime.ToUtc(end ? calendarEvent.End : calendarEvent.Start, calendarEvent.TimeZoneId);
}
