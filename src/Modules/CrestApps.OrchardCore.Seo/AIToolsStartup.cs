using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Seo.AI.Access;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Seo;

/// <summary>
/// Registers the AI tools added after the first three (see <see cref="AIStartup"/>) whenever the AI agent feature is
/// on: the structured data check and the SEO Expert agent's tools, which read the page audits and write only drafts.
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
        services.AddCoreAITool<GetContentItemStructuredDataTool>(GetContentItemStructuredDataTool.TheName)
            .WithTitle(S["Get content item structured data"])
            .WithDescription(S["Returns the JSON-LD a content item's page publishes, built by the same engine as the page, or says that its content type publishes none. Use it to check the result after configuring schema.org or to answer \"what do search engines see for this item\"."])
            .WithCategory(S["Search engine optimization"])
            .AsRead()
            .RequirePolicy<ViewStructuredDataPolicy>()
            .Selectable();

        services.AddCoreAITool<GetSiteSeoOverviewTool>(GetSiteSeoOverviewTool.TheName)
            .WithTitle(S["Get site SEO overview"])
            .WithDescription(S["Sums up the site's SEO page audits: the average score of each lens, the pages in each grade and the issues found on the most pages."])
            .WithCategory(S["Search engine optimization"])
            .AsRead()
            .RequirePermission(AdvancedSeoPermissionsProvider.ViewSeoReports)
            .Selectable();

        services.AddCoreAITool<FindSeoPagesTool>(FindSeoPagesTool.TheName)
            .WithTitle(S["Find SEO pages"])
            .WithDescription(S["Finds audited pages by lens score, grade, failed check, content type or title, lowest score first."])
            .WithCategory(S["Search engine optimization"])
            .AsRead()
            .RequirePermission(AdvancedSeoPermissionsProvider.ViewSeoReports)
            .Selectable();

        services.AddCoreAITool<GetPageSeoReportTool>(GetPageSeoReportTool.TheName)
            .WithTitle(S["Get page SEO report"])
            .WithDescription(S["Returns the scores of a page and the checks it fails, with the fix each check recommends, and can audit the page again first."])
            .WithCategory(S["Search engine optimization"])
            .AsRead()
            .RequirePermission(AdvancedSeoPermissionsProvider.ViewSeoReports)
            .Selectable();

        services.AddCoreAITool<GetPageMarkdownTool>(GetPageMarkdownTool.TheName)
            .WithTitle(S["Get page Markdown"])
            .WithDescription(S["Reads a published page as crawlers see it: its head tags, headings, JSON-LD and main content as Markdown."])
            .WithCategory(S["Search engine optimization"])
            .AsRead()
            .RequirePermission(AdvancedSeoPermissionsProvider.ViewSeoReports)
            .Selectable();

        services.AddCoreAITool<UpdateSeoMetadataTool>(UpdateSeoMetadataTool.TheName)
            .WithTitle(S["Update SEO metadata"])
            .WithDescription(S["Saves a new page title and meta description to a draft of a content item. Never publishes."])
            .WithCategory(S["Search engine optimization"])
            .AsWrite()
            .RequirePolicy<EditSeoContentItemPolicy>()
            .Selectable();

        services.AddCoreAITool<UpdateSearchOptimizationTool>(UpdateSearchOptimizationTool.TheName)
            .WithTitle(S["Update search optimization"])
            .WithDescription(S["Saves the focus keyphrase, target questions and cornerstone flag to a draft of a content item. Never publishes."])
            .WithCategory(S["Search engine optimization"])
            .AsWrite()
            .RequirePolicy<EditSeoContentItemPolicy>()
            .Selectable();

        services.AddCoreAITool<ProposeContentEditTool>(ProposeContentEditTool.TheName)
            .WithTitle(S["Propose content edit"])
            .WithDescription(S["Replaces one passage of a content item's Markdown or HTML body in a draft. Never publishes."])
            .WithCategory(S["Search engine optimization"])
            .AsWrite()
            .RequirePolicy<EditSeoContentItemPolicy>()
            .Selectable();
    }
}
