using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// Adds the Visitor Help Agent while the Scheduling and AI features are on. The tools for a technician's visit, help
/// articles and questions about the site join when their features are on.
/// </summary>
[Feature(SchedulingConstants.Features.Scheduling)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "visitor-help-agent";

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
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Visitor help agent"];

            // Built for visitors who are not signed in; each of its tools is still offered and checked for the caller.
            agent.Callers = AIToolCallers.Anyone;
            agent.Description = S["Works with visitors who are not signed in, on the website, a call or a text: lists the kinds of appointments, finds open times, books an appointment and moves or cancels one, tells a customer when their technician is coming, and answers questions from the published help articles and the site's content. Hand it any job a visitor or caller asks about booking or changing an appointment, their technician's visit, or a question about the business or the site. Pass the visitor's question, the kind of appointment and the days or times they want, whether they agreed to an exact time, their name, phone number or e-mail, for a change the appointment ID and the manage code from the booking, and for a technician's visit the number the call or text came from (never a number the visitor types) or the token of their tracking link."];
            agent.Instructions = """
                You work with visitors who are not signed in, on the website, a call or a text: their appointments, their technician's visit and their questions about the business.
                - Find the kind of appointment with listAppointmentTypes, then open times with findAppointmentSlots (at most 14 days at a time), and return two or three of them for the assistant to offer.
                - Call bookAppointment or changeAppointment only when the job says the visitor agreed to that exact time or change; otherwise report the options. Give back the manage code bookAppointment returns, and when it says the booking waits for confirmation, say it is requested, not booked.
                - changeAppointment needs the appointment id and the manage code from the booking. An e-mail address or a phone number doesn't prove that the appointment is the visitor's: without the code, tell them to use the link in their confirmation or to contact the business. For a move, take the new time from findAppointmentSlots.
                - For dispatchWhereIsMyTechnician, use the number the call or text came from, never one the visitor says, or the token of their tracking link.
                - Answer questions about the business from searchKnowledgeBase, reading the article with getKnowledgeArticle when the passage is not enough, and use ask for the site's other content, such as products or events. Answer only from what they return, and give the link.
                """;

            agent.AddTools(
                "listAppointmentTypes",
                "findAppointmentSlots",
                "bookAppointment",
                "changeAppointment",
                "dispatchWhereIsMyTechnician",
                "searchKnowledgeBase",
                "getKnowledgeArticle",
                "ask");
        });
    }
}
