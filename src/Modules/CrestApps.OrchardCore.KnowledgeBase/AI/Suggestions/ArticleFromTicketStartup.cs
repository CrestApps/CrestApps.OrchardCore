using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Tickets;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions;

/// <summary>
/// Article from a ticket in AI Suggestions: a draft knowledge article from a solved ticket.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(AISuggestionsConstants.Feature.Area, TicketsConstants.Features.Tickets)]
public sealed class ArticleFromTicketStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAISuggestionKind<KnowledgeArticleFromTicketKind>();
}
