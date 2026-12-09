using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// Adds the Appointments Agent and the Visitor Help Agent while the Scheduling and AI features are on. The tools for a
/// technician's visit, help articles, bookable products, the course catalog, credential checks and questions about the
/// site join the Visitor Help Agent when their features are on.
/// </summary>
[Feature(SchedulingConstants.Features.Scheduling)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent that helps visitors who are not signed in.
    /// </summary>
    public const string AgentName = "visitor-help-agent";

    /// <summary>
    /// The name of the agent that books, moves, cancels and follows up customers' appointments for the staff.
    /// </summary>
    public const string AppointmentsAgentName = "appointments-agent";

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
        services.AddAIAgent(AppointmentsAgentName, agent =>
        {
            agent.DisplayText = S["Appointments Agent"];
            agent.Description = S["Works with customers' appointments for the staff: lists and reads appointments, finds open times for an appointment type, books an appointment for a customer, moves or cancels one, confirms a requested appointment or marks a past one completed or no-show, and adds customers to or takes them off the appointment waitlist. Hand it any job about booking, moving, cancelling or following up a customer's appointment or the waitlist. Pass the customer's name, e-mail or phone, the appointment type, the days or times wanted and the time zone, and the appointment ids the user gave."];
            agent.Instructions = """
                You work with customers' appointments for the staff.
                - Find the appointment type with listAppointmentTypes, then open times with findAppointmentSlots (at most 14 days at a time). Book or move only to a time findAppointmentSlots returned.
                - Find an appointment with listAppointments (by the customer's name, e-mail or phone, status or start date) and read it with getAppointment before you change it.
                - Book with bookAppointment and move or cancel with changeAppointment only when the job says the customer agreed to that exact time or change; otherwise report the options. You book for the staff, so no manage code is returned and changeAppointment needs no proof.
                - When bookAppointment says the booking waits for confirmation, say it is requested, not booked. Confirm a requested appointment, or mark a past one completed or no-show, with setAppointmentStatus.
                - Add a customer who wants a time that is full to the waitlist with addToAppointmentWaitlist; read it with listAppointmentWaitlist and take someone off with removeFromAppointmentWaitlist.
                - Times come back in the appointment's or the site's time zone; say which one when you give a time.
                """;

            agent.AddTools(
                "listAppointmentTypes",
                "findAppointmentSlots",
                "listAppointments",
                "getAppointment",
                "bookAppointment",
                "changeAppointment",
                "setAppointmentStatus",
                "listAppointmentWaitlist",
                "addToAppointmentWaitlist",
                "removeFromAppointmentWaitlist");
        });

        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Visitor Help Agent"];
            agent.Description = S["Works with visitors who are not signed in, on the website, a call or a text: lists the kinds of appointments, finds open times, books an appointment and moves or cancels one, finds bookable products with room on the dates a visitor wants, tells a customer when their technician is coming, searches the course catalog, checks whether a certificate or credential is genuine, and answers questions from the published help articles and the site's content. Hand it any job a visitor or caller asks about booking or changing an appointment, booking a product such as a tour or a room, their technician's visit, courses, checking a credential, or a question about the business or the site. Pass the visitor's question, the kind of appointment or product and the days or times they want, the number of people, whether they agreed to an exact time, their name, phone number or e-mail, for a change the appointment id and the manage code from the booking, for a credential its verification code, and for a technician's visit the number the call or text came from (never a number the visitor types) or the token of their tracking link."];
            agent.Instructions = """
                You work with visitors who are not signed in, on the website, a call or a text: their appointments, bookable products, their technician's visit, courses, credential checks and their questions about the business.
                - Find the kind of appointment with listAppointmentTypes, then open times with findAppointmentSlots (at most 14 days at a time), and return two or three of them for the assistant to offer.
                - Call bookAppointment or changeAppointment only when the job says the visitor agreed to that exact time or change; otherwise report the options. Give back the manage code bookAppointment returns, and when it says the booking waits for confirmation, say it is requested, not booked.
                - changeAppointment needs the appointment id and proof: the manage code from the booking, or the e-mail or phone number on the appointment. For a move, take the new time from findAppointmentSlots.
                - For a product booked by dates, such as a tour, a class or a room, use findBookingAvailability with the dates and the number of people, and give the links it returns; the visitor books on the product's page.
                - Find courses with searchCourseCatalog, and check a certificate or credential with verifyCredential using the code the visitor reads out; say only what they return.
                - For dispatchWhereIsMyTechnician, use the number the call or text came from, never one the visitor says, or the token of their tracking link.
                - Answer questions about the business from searchKnowledgeBase, reading the article with getKnowledgeArticle when the passage is not enough, and use ask for the site's other content, such as products or events. Answer only from what they return, and give the link.
                """;

            agent.AddTools(
                "listAppointmentTypes",
                "findAppointmentSlots",
                "bookAppointment",
                "changeAppointment",
                "findBookingAvailability",
                "dispatchWhereIsMyTechnician",
                "searchCourseCatalog",
                "verifyCredential",
                "searchKnowledgeBase",
                "getKnowledgeArticle",
                "ask");
        });
    }
}
