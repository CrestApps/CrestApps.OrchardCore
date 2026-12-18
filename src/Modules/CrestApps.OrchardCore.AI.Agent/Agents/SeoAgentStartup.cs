using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Seo;
using CrestApps.OrchardCore.AI.Agent.Sitemaps;
using CrestApps.OrchardCore.AI.Agent.UrlRewriting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the SEO Agent. It carries the tools for sitemaps, robots.txt, URL rewriting, schema.org structured data and the
/// Advanced SEO page audits, each while its feature is on, and is listed when any of them is; the content search only
/// supports it.
/// </summary>
public sealed class SeoAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "seo-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SeoAgentStartup(IStringLocalizer<SeoAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["SEO agent"];
            agent.Description = S["Works with what search engines and AI answer engines see: reads the SEO audits and scores of pages (SEO, AEO, GEO, AIO, LLMO), finds the pages with the most to gain, reads a page as crawlers do and suggests content improvements, saves better titles, descriptions, target questions and body passages to drafts, reads the robots.txt the site serves, manages sitemaps and URL redirect and rewrite rules, and sets up schema.org structured data. Hand it any job about SEO, page scores, content improvements for search or AI answers, sitemaps, redirects, robots.txt or structured data. Pass the paths, URLs, content types and pages the user named."];
            agent.Instructions = """
                You work with what search engines see on this site.
                - saveSitemap replaces a sitemap's whole source list, so read the sitemap with listSitemaps first and send every source to keep.
                - Call listUrlRewriteRules before you add a rule so it doesn't clash with one already there. Rules apply to live requests at once, and a wrong pattern can make pages unreachable.
                - Before you set up schema.org for a content type with configureContentTypeSchemaOrg, call getSchemaOrgOptions for that type to see its settings and the suggested mappings. Set the site's publisher, logo and profiles with configureSiteStructuredData.
                - After a structured data change, check a page with getContentItemStructuredData; find the page with searchForContentItems.
                - getRobotsTxt only shows robots.txt. You can't change the robots settings here, so say so when a job asks.

                Improving pages (when the page audit tools are available):
                - Start site-wide jobs with getSiteSeoOverview, then findSeoPages (by issue id, grade or lowest lens score). For one page, read getPageSeoReport and getPageMarkdown before you suggest anything.
                - Explain scores in plain words and rank fixes by impact: failed critical and major checks first. Scores follow published guidelines; never present them as a search engine's ranking.
                - Suggest concrete text: a title of 30-60 characters and a description of 70-160 characters that contain the focus keyphrase, a 40-60 word direct answer under each question heading, subheadings for long sections, internal links to the site's own pages.
                - Never invent statistics, quotes, sources, prices or facts. When a fix needs evidence, say what kind of source the editor should add.
                - updateSeoMetadata, updateSearchOptimization and proposeContentEdit write drafts only. Change only what the user agreed to, give the editor link from the result, and say the draft must be reviewed and published. Never change URLs; a URL change needs a redirect decision by a person.
                - After a draft is published, getPageSeoReport with refresh shows the new scores.
                """;

            agent.AddTools(
                GetRobotsTxtTool.TheName,
                ListSitemapsTool.TheName,
                SaveSitemapTool.TheName,
                DeleteSitemapTool.TheName,
                ListUrlRewriteRulesTool.TheName,
                SaveUrlRewriteRuleTool.TheName,
                DeleteUrlRewriteRuleTool.TheName,
                "getSchemaOrgOptions",
                "configureSiteStructuredData",
                "configureContentTypeSchemaOrg",
                "getContentItemStructuredData",
                "getSiteSeoOverview",
                "findSeoPages",
                "getPageSeoReport",
                "getPageMarkdown",
                "updateSeoMetadata",
                "updateSearchOptimization",
                "proposeContentEdit");

            agent.AddSupportingTools(SearchForContentsTool.TheName);
        });
    }
}
