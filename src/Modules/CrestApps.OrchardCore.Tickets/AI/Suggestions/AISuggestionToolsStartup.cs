using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// The ticket suggestions as AI tools: each acts as the user who chats and checks what they may do with the ticket.
/// </summary>
[RequireFeatures(AISuggestionsConstants.Feature.Area, AIFeatureIds.Agent)]
public sealed class AISuggestionToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionToolsStartup"/> class.
    /// </summary>
    public AISuggestionToolsStartup(IStringLocalizer<AISuggestionToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The tools join the AI Suggestions Agent only while Tickets is on.
        services.AddAISuggestionsAgentTools(
            AISuggestionTool<TicketTriageKind>.ToolName(TicketTriageKind.KindName),
            AISuggestionTool<TicketSummaryKind>.ToolName(TicketSummaryKind.KindName),
            AISuggestionTool<TicketResolutionKind>.ToolName(TicketResolutionKind.KindName),
            AISuggestionTool<TicketDraftReplyKind>.ToolName(TicketDraftReplyKind.KindName));

        services.AddCoreAITool<AISuggestionTool<TicketTriageKind>>(AISuggestionTool<TicketTriageKind>.ToolName(TicketTriageKind.KindName))
            .WithTitle(S["Suggest ticket triage"]).WithDescription(S["Suggests a ticket's category, priority and desk as a draft the user accepts."]).WithCategory(S["Tickets"]).AsWrite().RequirePolicy<AISuggestionToolPolicy<TicketTriageKind>>().Selectable();
        services.AddCoreAITool<AISuggestionTool<TicketSummaryKind>>(AISuggestionTool<TicketSummaryKind>.ToolName(TicketSummaryKind.KindName))
            .WithTitle(S["Summarize ticket"]).WithDescription(S["Summarizes a ticket and says the next step."]).WithCategory(S["Tickets"]).AsWrite().RequirePolicy<AISuggestionToolPolicy<TicketSummaryKind>>().Selectable();
        services.AddCoreAITool<AISuggestionTool<TicketResolutionKind>>(AISuggestionTool<TicketResolutionKind>.ToolName(TicketResolutionKind.KindName))
            .WithTitle(S["Suggest ticket resolution"]).WithDescription(S["Suggests how to resolve a ticket from the articles and the account's solved tickets."]).WithCategory(S["Tickets"]).AsWrite().RequirePolicy<AISuggestionToolPolicy<TicketResolutionKind>>().Selectable();
        services.AddCoreAITool<AISuggestionTool<TicketDraftReplyKind>>(AISuggestionTool<TicketDraftReplyKind>.ToolName(TicketDraftReplyKind.KindName))
            .WithTitle(S["Draft ticket reply"]).WithDescription(S["Drafts a reply to a ticket's customer; the draft is never sent."]).WithCategory(S["Tickets"]).AsWrite().RequirePolicy<AISuggestionToolPolicy<TicketDraftReplyKind>>().Selectable();
    }
}
