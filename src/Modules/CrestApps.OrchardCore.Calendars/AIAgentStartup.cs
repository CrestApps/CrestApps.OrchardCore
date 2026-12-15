using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars;

/// <summary>
/// Adds the Calendar Agent and the Calendar Setup Agent while the Calendars and AI features are on. The team availability
/// tool joins when Team Calendars is on, the feed address and .ics tools when Calendar Feeds is on, the subscription tools
/// when External Calendars is on, the appointment type tools when Scheduling is on, and the record tools when AI Agent is
/// on. Customers' appointments are the Appointments Agent's, which Scheduling adds.
/// </summary>
[Feature(CalendarsConstants.Features.Calendars)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent that works with calendar events.
    /// </summary>
    public const string CalendarAgentName = "calendar-agent";

    /// <summary>
    /// The name of the agent that sets up calendars and appointment types.
    /// </summary>
    public const string CalendarSetupAgentName = "calendar-setup-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(CalendarAgentName, agent =>
        {
            agent.DisplayText = S["Calendar Agent"];
            agent.Description = S["Works with calendar events: finds events, free time and the times a team is free, adds, moves, changes, cancels and deletes events, answers invitations, exports a calendar as an .ics file and imports the events of an .ics file from the media library. Hand it any job about meetings, events, invitations, someone's free time, or moving events in or out of a calendar as a file. It does not book or change customers' appointments; that is the Appointments Agent's work. Pass the dates, times and time zone, the people and calendars, the media path of a file to import, and the ids the user gave."];
            agent.Instructions = """
                You work with calendar events.
                - Turn relative dates such as "tomorrow" or "next Tuesday" into exact dates and times, and keep the time zone you were given; when none was given, say which one you used.
                - Find an event with findCalendarEvents and read it with getCalendarEvent before you change it. Use moveCalendarEvent when only the time changes and updateCalendarEvent for anything else; for a repeating event, say which occurrences.
                - To check or invite another person, find their user id with searchForUsers first; findFreeTime, getTeamAvailability and createCalendarEvent take user ids.
                - Check findFreeTime or getTeamAvailability before you add an event or offer a time, and use only times they show as free.
                - Cancel an event with cancelCalendarEvent, which keeps it and tells the attendees. Use deleteCalendarEvent only when the job asks for the event to be deleted.
                - exportCalendar gives a link that downloads the calendar as an .ics file; give the link. importCalendarEvents reads an .ics file already in the media library: an event imported before is updated, not added twice.
                - Booking, moving or cancelling a customer's appointment and the appointment waitlist are not among your tools; say that the Appointments Agent does them.
                """;

            agent.AddTools(
                "listCalendars",
                "findCalendarEvents",
                "getCalendarEvent",
                "findFreeTime",
                "getTeamAvailability",
                "createCalendarEvent",
                "moveCalendarEvent",
                "updateCalendarEvent",
                "cancelCalendarEvent",
                "deleteCalendarEvent",
                "respondToCalendarEvent",
                "listCalendarCategories",
                "exportCalendar",
                "importCalendarEvents");

            agent.AddSupportingTools("searchForUsers");
        });

        services.AddAIAgent(CalendarSetupAgentName, agent =>
        {
            agent.DisplayText = S["Calendar Setup Agent"];
            agent.Description = S["Works with how calendars and appointments are set up: creates, changes and deletes calendars, shares them with users and roles, manages event categories, resets a calendar's private feed address, connects a calendar to an outside calendar or disconnects it and syncs it now, creates, changes and deletes appointment types, manages the staff, rooms and equipment that take appointments, and manages the friendly time zone names shown in time zone pickers. Hand it any job about setting up calendars, calendar sharing, event categories, calendar feeds, outside calendar subscriptions, appointment types, bookable resources or friendly time zone names. Pass the names or ids of the calendars, categories and appointment types, the users and roles, the provider and how often to sync, the time zone and the settings the user gave."];
            agent.Instructions = """
                You work with the setup of calendars and appointment types.
                - Read a calendar with getCalendar before you change it with saveCalendar or shareCalendar. shareCalendar replaces every share, so pass the current shares to keep along with the new ones.
                - deleteCalendar removes the calendar and every event on it, with no undo, and is refused for a calendar a module manages.
                - resetCalendarFeedAddress stops the old address at once and does not return the new one; say that the calendar's manager copies it from the address page.
                - setCalendarSubscription connects a calendar to an outside calendar, changes how it syncs, or disconnects it; fields left out keep their value. Pass an address only when it is public; a private address, one with a key or token in it, is typed on the calendar's Subscription card. No address is ever returned. syncCalendarSubscription syncs a connected calendar now and says what changed or why it failed.
                - Read an appointment type with getAppointmentType before you change it with saveAppointmentType. When the type has appointments, turn it off with saveAppointmentType instead of deleting it.
                - For the staff, rooms and equipment that take appointments, use listRecords, getRecord, saveRecord and deleteRecord with the schedulingResource kind. For the friendly time zone names in time zone pickers, use them with the timeZoneMap kind; listRecords with no kind lists the kinds.
                """;

            agent.AddTools(
                "listCalendars",
                "listCalendarCategories",
                "getCalendar",
                "saveCalendar",
                "shareCalendar",
                "deleteCalendar",
                "saveCalendarCategory",
                "deleteCalendarCategory",
                "resetCalendarFeedAddress",
                "setCalendarSubscription",
                "syncCalendarSubscription",
                "listAppointmentTypes",
                "getAppointmentType",
                "saveAppointmentType",
                "deleteAppointmentType",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");

            agent.AddSupportingTools("searchForUsers");
        });
    }
}
