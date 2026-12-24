using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Dispatch;

/// <summary>
/// Adds the Dispatch Agent while the Dispatch and AI features are on. The service territory tool joins when its feature
/// is on.
/// </summary>
[Feature(DispatchConstants.Features.Dispatch)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "dispatch-agent";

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
            agent.DisplayText = S["Dispatch agent"];
            agent.Description = S["Works with field service visits and the dispatch board: lists and reads visits, makes visits for work orders, finds the technicians who can do a visit, moves a visit to another time or technician, pins and unassigns visits, moves them to 'Dispatched', 'En route', 'On site' or 'Paused', and closes them. It also shows a day's dispatch board, proposes a better day, gives the field service KPIs and finds the service territory that covers an address. Hand it any job about visits, technicians' days, scheduling or dispatching field work, or field service KPIs. Pass the visit or work order numbers (such as V-000012 or WO-000012), the days, technicians, teams and addresses the user gave."];
            agent.Instructions = """
                You work with field service visits and the dispatch board.
                - Find a visit with listVisits or getVisit, or a work order's visits with workOrderStatus, before you change it. Days and times are in the dispatch time zone.
                - Before you give a visit a technician or a time, check who can do it with dispatchFindTechnician, then move it with dispatchRescheduleVisit.
                - dispatchOptimizeAndExplain first only proposes moves. Explain them, and call it again with visit numbers in apply only for the moves the job says the dispatcher approved.
                - Use updateVisit only to pin, unpin or unassign a visit, setVisitStatus to move it along, and closeVisit to end it; closing is final and can notify the customer.
                - findServiceTerritory geocodes a street address with a billable call, so pass a postal code or a latitude and longitude when the job gives one.
                """;

            agent.AddTools(
                "listVisits",
                "getVisit",
                "createVisits",
                "updateVisit",
                "setVisitStatus",
                "closeVisit",
                "dispatchFindTechnician",
                "dispatchOptimizeAndExplain",
                "dispatchRescheduleVisit",
                "getDispatchBoard",
                "getFieldServiceKpis",
                "workOrderStatus",
                "findServiceTerritory");
        });
    }
}
