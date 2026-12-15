using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Adds the AI Suggestions Agent while the AI Suggestions and AI Agent features are on. Each module adds the tool of
/// its own suggestion kinds (tickets, help articles, projects, expenses, time), so a tool joins only when its module
/// is on.
/// </summary>
[RequireFeatures(AISuggestionsConstants.Feature.Area, AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent that asks for AI suggestions on records.
    /// </summary>
    public const string AgentName = "ai-suggestions-agent";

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
            agent.DisplayText = S["AI Suggestions Agent"];
            agent.Description = S["Asks for AI suggestions on records, which wait on the record's page for a person to accept, change or dismiss: a ticket's triage (category, priority, desk), summary, resolution or draft reply, a help article drafted from a solved ticket, a project plan draft, the fields read from an expense receipt, and the signed-in person's time entries for a day. Hand it any job that asks to suggest, draft, summarize or triage one of these. Pass the ticket number or id, the project, the expense item, or the day the user gave."];
            agent.Instructions = """
                You ask for AI suggestions on records. A suggestion is a draft: it is shown on the record's page and changes nothing until a person accepts it.
                - Call the suggestion tool of the record's kind with the record the job names; each tool checks that the signed-in user may work with that record.
                - Tell the user the suggestion is waiting on the record's page, and give what it says when the tool returns it. Never say a suggestion was applied or a reply was sent.
                - A draft reply is never sent to the customer; a person sends it from the ticket.
                - When the job names no record, ask which one rather than guessing.
                """;

            agent.AddTools(
                "suggestTicketTriage",
                "suggestTicketSummary",
                "suggestTicketResolution",
                "suggestTicketDraftReply",
                "suggestArticleFromTicket",
                "suggestProjectPlan",
                "suggestReceiptExtraction",
                "suggestTimeEntries");
        });
    }
}
