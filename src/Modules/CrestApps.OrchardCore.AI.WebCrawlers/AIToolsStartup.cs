using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.WebCrawlers.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.WebCrawlers;

/// <summary>
/// Registers the AI tools that list, save, delete and run web crawlers. Saving, deleting and running a crawler crawls a
/// website and spends embedding tokens, so those tools ask for approval.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListAIWebCrawlersTool>(ListAIWebCrawlersTool.TheName)
            .WithTitle(S["List AI web crawlers"])
            .WithDescription(S["Lists the web crawlers that feed web AI data sources, with site, sitemap, limits, URL patterns, data source, enabled state and schedule, with optional name search or one crawler by ID."])
            .WithCategory(S["AI knowledge"])
            .AsRead()
            .RequirePermission(WebCrawlerPermissions.ManageWebCrawlers)
            .Selectable();

        services.AddCoreAITool<SaveAIWebCrawlerTool>(SaveAIWebCrawlerTool.TheName)
            .WithTitle(S["Save AI web crawler"])
            .WithDescription(S["Creates a web crawler for a public website, or updates one by ID. It needs an existing web AI data source. Saving queues a full synchronization of that data source, which crawls the site and spends embedding tokens in the background."])
            .WithCategory(S["AI knowledge"])
            .AsExternal()
            .RequirePermission(WebCrawlerPermissions.ManageWebCrawlers)
            .Selectable();

        services.AddCoreAITool<DeleteAIWebCrawlerTool>(DeleteAIWebCrawlerTool.TheName)
            .WithTitle(S["Delete AI web crawler"])
            .WithDescription(S["Deletes a web crawler. Its pages stop being refreshed in the knowledge base."])
            .WithCategory(S["AI knowledge"])
            .AsDestructive()
            .RequirePermission(WebCrawlerPermissions.ManageWebCrawlers)
            .Selectable();

        services.AddCoreAITool<RunAIWebCrawlerTool>(RunAIWebCrawlerTool.TheName)
            .WithTitle(S["Run AI web crawler"])
            .WithDescription(S["Re-crawls one website now and queues its new, changed and removed pages for indexing, returning the three counts. It sends requests to the website and spends embedding tokens for every changed page."])
            .WithCategory(S["AI knowledge"])
            .AsExternal()
            .RequirePermission(WebCrawlerPermissions.ManageWebCrawlers)
            .Selectable();
    }
}
