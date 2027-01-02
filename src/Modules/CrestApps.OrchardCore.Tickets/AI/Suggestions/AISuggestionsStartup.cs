using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// The ticket suggestions of AI Suggestions: triage, summary, suggested resolution and draft reply. The desk's AI
/// assistant (<see cref="TicketAssistant"/>) answers them, with its profile and settings; its panel on the ticket offers
/// them and its workflow task triages through them.
/// </summary>
[RequireFeatures(AISuggestionsConstants.Feature.Area)]
public sealed class AISuggestionsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ITicketAIModelProvider, TicketAssistantModelProvider>();
        services.AddScoped<TicketAIReader>();
        services.AddScoped<ITimeActivityTextRule, TicketTimeActivityTextRule>();
        services.AddTicketAISourceProvider<SolvedTicketAISourceProvider>();
        services.AddAISuggestionKind<TicketTriageKind>();
        services.AddAISuggestionKind<TicketSummaryKind>();
        services.AddAISuggestionKind<TicketResolutionKind>();
        services.AddAISuggestionKind<TicketDraftReplyKind>();
    }
}
