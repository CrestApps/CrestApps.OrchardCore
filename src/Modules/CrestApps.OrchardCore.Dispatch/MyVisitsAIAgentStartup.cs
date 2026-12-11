using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Dispatch;

/// <summary>
/// Adds the My Visits Agent for technicians while the Field page (Dispatch Mobile) and the AI Agent features are on. It
/// works only on the signed-in technician's own visits.
/// </summary>
[Feature(DispatchConstants.Features.Mobile)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyVisitsAIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "my-visits-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyVisitsAIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyVisitsAIAgentStartup(IStringLocalizer<MyVisitsAIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["My Visits Agent"];
            agent.Description = S["Works with the signed-in technician's own field visits, as the Field page does: lists their visits from today with the work orders, gives one visit in full with its checklists, lines and what it still needs, moves a visit to En route, On site, Paused, Completed or Incomplete, and records the work done (checklist answers, notes, parts used, the customer's sign-off by name and a follow-up). Hand it any job a technician asks about their own visits today or the work on one. Pass the visit or work order number (such as V-000012 or WO-000012), the status, and the answers, parts, notes and names the technician gave. It never works on another person's visits."];
            agent.Instructions = """
                You work with the signed-in technician's own visits only; never ask for or use another person's name or ID.
                - Find the visit with listMyVisits, and give it the visit to read its checklists (with the question IDs and checklist index) and lines before you record answers or parts used.
                - Use setMyVisitStatus to move a visit along; it offers only the next statuses listMyVisits shows. Completed also completes the work order and is refused with what is missing, such as unanswered questions, the customer's sign-off or photos; record what you can with recordMyVisitWork and report the rest.
                - recordMyVisitWork takes several changes at once and reports each one; say which were refused and why.
                - Record a sign-off only with the name the customer gave when they signed off the work. Photos and drawn signatures are taken on the Field page.
                """;

            agent.AddTools(
                "listMyVisits",
                "setMyVisitStatus",
                "recordMyVisitWork");
        });
    }
}
