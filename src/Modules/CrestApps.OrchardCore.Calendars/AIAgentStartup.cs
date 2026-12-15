using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars;

/// <summary>
/// Adds the Calendar Agent and the Calendar Setup Agent while the Calendars and AI features are on. The team availability
/// tool joins when Team Calendars is on, the feed address tool when Calendar Feeds is on, the appointment tools when
/// Scheduling is on, and the time zone and record tools when their features are on.
/// </summary>
[Feature(CalendarsConstants.Features.Calendars)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent that works with calendar events and appointments.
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
            agent.Description = S["Works with calendar events and appointments: finds events, free time and the times a team is free, adds, moves, changes, cancels and deletes events, answers invitations, lists and reads appointments and confirms them or marks them completed or no-show, finds open times for an appointment type, and adds people to or takes them off the appointment waitlist. Hand it any job about meetings, events, invitations, someone's free time, appointments or the waitlist. Pass the dates, times and time zone, the people, calendars and appointment type, and the ids the user gave."];
            agent.Instructions = """
                You work with calendar events and appointments.
                - Turn relative dates such as "tomorrow" or "next Tuesday" into exact dates and times, and keep the time zone you were given; when none was given, say which one you used.
                - Find an event with findCalendarEvents and read it with getCalendarEvent before you change it. Use moveCalendarEvent when only the time changes and updateCalendarEvent for anything else; for a repeating event, say which occurrences.
                - To check or invite another person, find their user id with searchForUsers first; findFreeTime, getTeamAvailability and createCalendarEvent take user ids.
                - Check findFreeTime, getTeamAvailability or findAppointmentSlots before you add an event or offer a time, and use only times they show as free.
                - Cancel an event with cancelCalendarEvent, which keeps it and tells the attendees. Use deleteCalendarEvent only when the job asks for the event to be deleted.
                - Find an appointment with listAppointments before you set its status with setAppointmentStatus. Booking, moving and cancelling appointments are not among your tools, so say so when a job asks for them.
                """;

            agent.AddTools(
                "searchForUsers",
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
                "listAppointments",
                "getAppointment",
                "setAppointmentStatus",
                "listAppointmentWaitlist",
                "addToAppointmentWaitlist",
                "removeFromAppointmentWaitlist",
                "listAppointmentTypes",
                "findAppointmentSlots");
        });

        services.AddAIAgent(CalendarSetupAgentName, agent =>
        {
            agent.DisplayText = S["Calendar Setup Agent"];
            agent.Description = S["Works with how calendars and appointments are set up: creates, changes and deletes calendars, shares them with users and roles, manages event categories, resets a calendar's private feed address, creates, changes and deletes appointment types, and manages the staff, rooms and equipment that take appointments. Hand it any job about setting up calendars, calendar sharing, event categories, calendar feeds, appointment types or bookable resources. Pass the names or ids of the calendars, categories and appointment types, the users and roles, the time zone and the settings the user gave."];
            agent.Instructions = """
                You work with the setup of calendars and appointment types.
                - Read a calendar with getCalendar before you change it with saveCalendar or shareCalendar. shareCalendar replaces every share, so pass the current shares to keep along with the new ones.
                - deleteCalendar removes the calendar and every event on it, with no undo, and is refused for a calendar a module manages.
                - resetCalendarFeedAddress stops the old address at once and does not return the new one; say that the calendar's manager copies it from the address page.
                - Read an appointment type with getAppointmentType before you change it with saveAppointmentType. When the type has appointments, turn it off with saveAppointmentType instead of deleting it.
                - Use listTimeZoneMaps to turn a friendly time zone name into the time zone you save.
                - For the staff, rooms and equipment that take appointments, use listRecords, getRecord, saveRecord and deleteRecord with the schedulingResource kind; listRecords with no kind lists the kinds.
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
                "listAppointmentTypes",
                "getAppointmentType",
                "saveAppointmentType",
                "deleteAppointmentType",
                "listTimeZoneMaps",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });
    }
}
