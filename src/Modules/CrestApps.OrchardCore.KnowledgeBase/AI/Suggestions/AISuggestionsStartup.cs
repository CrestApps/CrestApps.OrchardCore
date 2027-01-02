using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions;

/// <summary>
/// The knowledge base in AI Suggestions: its articles as sources of ticket suggestions.
/// </summary>
[RequireFeatures(AISuggestionsConstants.Feature.Area, TicketsConstants.Features.Tickets)]
public sealed class AISuggestionsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddTicketAISourceProvider<KnowledgeArticleAISourceProvider>();
}
