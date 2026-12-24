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
/// Advanced SEO site settings (llms.txt, AI crawlers, IndexNow), each while its feature is on, and is listed when any of
/// them is; the content search only supports it. Page scans and their fixes belong to the Advanced SEO module's SEO page
/// agent.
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
            agent.Description = S["Works with what search engines and AI answer engines see across the site: manages sitemaps and URL redirect and rewrite rules, reads the robots.txt the site serves, sets up schema.org structured data for the site and its content types, and changes the llms.txt, AI crawler and IndexNow settings. Hand it any site-wide SEO job about sitemaps, redirects, robots.txt, structured data, llms.txt, AI crawlers or IndexNow. Pass the paths, URLs and content types the user named. A scan of one page and the fixes to its findings belong to the SEO page agent."];
            agent.Instructions = """
                You work with what search engines see on this site.
                - saveSitemap replaces a sitemap's whole source list, so read the sitemap with listSitemaps first and send every source to keep.
                - Call listUrlRewriteRules before you add a rule so it doesn't clash with one already there. Rules apply to live requests at once, and a wrong pattern can make pages unreachable.
                - Before you set up schema.org for a content type with configureContentTypeSchemaOrg, call getSchemaOrgOptions for that type to see its settings and the suggested mappings. Set the site's publisher, logo and profiles with configureSiteStructuredData.
                - After a structured data change, check a page with getContentItemStructuredData; find the page with searchForContentItems.
                - getRobotsTxt shows robots.txt. configureAICrawlers changes only what it tells AI crawlers and previews the file; other robots rules, including the paths allowed AI crawlers must not read, are the Additional rules on the Robots settings page, so say so when a job asks.
                - configureLlmsTxt, configureAICrawlers and configureIndexNow read the settings when called with no arguments and change only the arguments given. Each change applies to the whole site at once.
                - getSiteSeoOverview sums up the site's page audits; scanning and fixing single pages is the SEO page agent's job.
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
                "configureLlmsTxt",
                "configureAICrawlers",
                "configureIndexNow",
                "submitToIndexNow");

            agent.AddSupportingTools(SearchForContentsTool.TheName);
        });
    }
}
