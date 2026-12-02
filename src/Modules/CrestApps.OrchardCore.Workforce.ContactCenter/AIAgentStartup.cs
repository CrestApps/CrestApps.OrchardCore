using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.ContactCenter;

/// <summary>
/// Adds the Workforce Planning Agent while the Workforce for Contact Center and AI features are on. The forecast tools
/// join when Workforce Forecasting is on, the intraday tools when Workforce Intraday is on, the adherence tools when
/// Workforce Adherence is on, the stage tools when Contact Center Time Tracker is on, and the record tools when their
/// feature is on.
/// </summary>
[Feature(WorkforceContactCenterConstants.Features.ContactCenter)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "workforce-planning-agent";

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
            agent.DisplayText = S["Workforce Planning Agent"];
            agent.Description = S["Works with contact center workforce planning: summarizes and reads forecasts and capacity plan projections, compares the day as it happens with the forecast, reforecasts the rest of today, offers and closes voluntary overtime or time off, shows who is out of adherence and an agent's adherence for a day, and records and deletes adherence exceptions. It also sets which Time Tracker stage each agent state and not-ready reason is recorded in, and gives contact center agents worker profiles. Hand it any job about contact center forecasts, staffing and capacity, intraday, voluntary overtime or time off, or schedule adherence. Pass the planning group, team or agent names, the day or date range, the time range and the reason the user gave."];
            agent.Instructions = """
                You work with forecasting, intraday and adherence for the contact center.
                - For planning groups, forecast events, capacity plans and adherence rule sets, use listRecords and getRecord with the record kind (planningGroup, forecastEvent, capacityPlan, adherenceRuleSet); listRecords with no kind lists the kinds. They are read-only here.
                - Forecasts are read here only: they are built, adjusted, activated and deleted on the Forecasts page.
                - Check getIntradayStatus before reforecastIntraday or postIntradayOffer, and post an offer only with the team, time range and number of places the job gives.
                - Read an agent's day with getAdherenceDay before you add an exception with addAdherenceException, and give it the reason the job states.
                - saveContactCenterTimeStages accepts only existing stage ids, so read them with getContactCenterTimeStages first.
                """;

            agent.AddTools(
                "workforceForecastSummary",
                "workforceOutOfAdherence",
                "listForecasts",
                "getForecast",
                "getCapacityPlanProjection",
                "getIntradayStatus",
                "reforecastIntraday",
                "postIntradayOffer",
                "closeIntradayOffer",
                "getAdherenceDay",
                "listAdherenceExceptions",
                "addAdherenceException",
                "deleteAdherenceException",
                "getContactCenterTimeStages",
                "saveContactCenterTimeStages",
                "createWorkersForAgents",
                "listRecords",
                "getRecord");
        });
    }
}
