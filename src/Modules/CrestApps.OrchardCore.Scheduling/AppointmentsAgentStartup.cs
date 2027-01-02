using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Scheduling.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// Adds the Appointments Agent, which does the work of the Appointments page for staff, while the Scheduling and AI features
/// are on. Visitors who book for themselves have the Visitor Help Agent.
/// </summary>
[Feature(SchedulingConstants.Features.Scheduling)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AppointmentsAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "appointments-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppointmentsAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AppointmentsAgentStartup(IStringLocalizer<AppointmentsAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Appointments agent"];
            agent.Description = S["Works with customers' appointments for the staff, such as visits, installations, consultations and repairs: finds an appointment by the customer's name, finds the open times of a kind of appointment, books, moves and cancels appointments, confirms them or marks them completed or no-show, and manages the waitlist. Hand it any job about a customer's visit or appointment. Meetings and other events on staff calendars belong to the calendar agent. Pass the customer's name, email and phone, the kind of appointment, the days and times the customer can or can't, and what the user said about them."];
            agent.Instructions = """
                You work with customers' appointments for the staff.
                - Find an appointment with listAppointments: give it words of the customer's name or of their organization, and the first day it can be on. Leave the status out. Read it with getAppointment when you need more.
                - To book or move one, look up the open times with findAppointmentSlots and take one of them; its start is in the site's time zone. Use the startUtc it returns, never one you worked out yourself. When the time asked for is not open, change nothing and offer the nearest open ones.
                - changeAppointment moves or cancels the appointment itself, with its people and its calendar event. Never book a second one instead of moving the first.
                - Book for the person who is named, with the email and phone number the job gives. When it gives none, look the contact up with listCrmRecords.
                - When the job names a ticket, or what the customer wrote, read the ticket first with getTicket (searchTickets finds it) and keep to the days and hours the customer gave there.
                - setAppointmentStatus confirms a requested appointment, or marks a past one completed or no-show.
                - When two appointments fit, ask which one is meant.
                """;

            agent.AddTools(
                ListAppointmentsTool.ToolName,
                GetAppointmentTool.ToolName,
                ListAppointmentTypesTool.ToolName,
                FindAppointmentSlotsTool.ToolName,
                BookAppointmentTool.ToolName,
                ChangeAppointmentTool.ToolName,
                SetAppointmentStatusTool.ToolName,
                ListAppointmentWaitlistTool.ToolName,
                AddToAppointmentWaitlistTool.ToolName,
                RemoveFromAppointmentWaitlistTool.ToolName);

            agent.AddSupportingTools("findParty", "searchTickets", "getTicket", "listCrmRecords");
        });
    }
}
