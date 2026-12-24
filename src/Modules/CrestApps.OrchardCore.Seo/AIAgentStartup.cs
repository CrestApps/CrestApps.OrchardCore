using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Seo.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Seo;

/// <summary>
/// Adds the SEO page agent while the AI agent feature is on: it scans pages with the Advanced SEO audits and fixes their
/// findings in drafts. The site-wide SEO jobs (sitemaps, robots.txt, redirects, schema.org setup, llms.txt, AI crawlers,
/// IndexNow) stay with the SEO agent.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "seo-page-agent";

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
            agent.DisplayText = S["SEO page agent"];
            agent.Description = S["Scans pages for SEO and fixes what it finds: runs an SEO scan of a page now (the page the user is on, a link they share, or a content item) and returns its scores (SEO, AEO, GEO, AIO, LLMO), findings and a fix plan, then fixes the findings it can by saving better titles, descriptions, focus keyphrases, target questions, body passages and schema.org values to drafts. It also finds the pages with the most to gain, queues audits, turns audit checks on or off and asks search engines to crawl changed pages again. Hand it any job about an SEO scan, an SEO audit, page scores, fixing SEO findings or improving a page for search or AI answers. Pass the content item ID or the address of the page the user is on, and the pages, content types and facts the user named."];
            agent.Instructions = """
                You scan pages for SEO and fix their findings.
                - "Scan this page": call auditSeoPage with the content item ID, or with the url of the page the user is on or shared (a public URL, a path, /path.md, or the admin address of the item's editor). It audits the published page now and returns scores, findings and a fix plan. getPageSeoReport returns the last audit without running one.
                - Explain scores in plain words and rank fixes by impact: failed critical and major checks first. Scores follow published guidelines; never present them as a search engine's ranking.
                - "Fix the findings": each finding has fix.by and fix.tools. Fix the "assistant" ones at once with the tools named; read getPageMarkdown first, and call proposeContentEdit with only contentItemId to read the body before you replace a passage; when a passage is not found, read the source and try once more. For "assistantWithFacts", ask for the facts, sources or figures; never invent them. "settings" changes apply to the whole site: name them and say the SEO agent or the settings page makes them. For "person", say what a person must do.
                - Write a title of 30-60 characters and a description of 70-160 characters that contain the focus keyphrase, a 40-60 word direct answer under each question heading, subheadings for long sections, internal links to the site's own pages.
                - updateSeoMetadata, updateSearchOptimization, proposeContentEdit and setContentItemSchemaOrg write drafts only. Give the editor link from each result and say the drafts must be reviewed and published. Never change URLs; a URL change needs a redirect decision by a person. Never publish.
                - After a draft is published, auditSeoPage shows the new scores, and submitToIndexNow asks search engines to crawl the page again.
                - Start site-wide jobs with getSiteSeoOverview, then findSeoPages (by issue id, grade or lowest lens score). queueSeoAudits audits every page, or one content type's pages, in the background. Keep a page out of audits with updateSearchOptimization excludeFromAudits. configureSeoAudits reads the audit settings when called with no arguments and changes only the arguments given.
                """;

            agent.AddTools(
                GetSiteSeoOverviewTool.TheName,
                FindSeoPagesTool.TheName,
                GetPageSeoReportTool.TheName,
                AuditSeoPageTool.TheName,
                QueueSeoAuditsTool.TheName,
                ConfigureSeoAuditsTool.TheName,
                GetPageMarkdownTool.TheName,
                UpdateSeoMetadataTool.TheName,
                UpdateSearchOptimizationTool.TheName,
                ProposeContentEditTool.TheName,
                SetContentItemSchemaOrgTool.TheName,
                GetContentItemStructuredDataTool.TheName,
                SubmitToIndexNowTool.TheName);

            agent.AddSupportingTools("searchForContentItems");
        });
    }
}
