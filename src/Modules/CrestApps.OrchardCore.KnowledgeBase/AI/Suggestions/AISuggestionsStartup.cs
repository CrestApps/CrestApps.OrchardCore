using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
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

/// <summary>
/// Article from a ticket as an AI tool, for the agent who chats.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(AISuggestionsConstants.Feature.Area, TicketsConstants.Features.Tickets, AIFeatureIds.Agent)]
public sealed class ArticleFromTicketToolStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArticleFromTicketToolStartup"/> class.
    /// </summary>
    public ArticleFromTicketToolStartup(IStringLocalizer<ArticleFromTicketToolStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The tool joins the AI Suggestions Agent only while this module is on.
        services.AddAISuggestionsAgentTools(AISuggestionTool<KnowledgeArticleFromTicketKind>.ToolName(KnowledgeArticleFromTicketKind.KindName));
        services.AddCoreAITool<AISuggestionTool<KnowledgeArticleFromTicketKind>>(AISuggestionTool<KnowledgeArticleFromTicketKind>.ToolName(KnowledgeArticleFromTicketKind.KindName))
            .WithTitle(S["Draft an article from a ticket"])
            .WithDescription(S["Drafts a knowledge article from a solved ticket's public thread; nothing is published until a person does."])
            .WithCategory(S["Knowledge base"])
            .AsWrite().RequirePolicy<AISuggestionToolPolicy<KnowledgeArticleFromTicketKind>>().Selectable();
    }
}
