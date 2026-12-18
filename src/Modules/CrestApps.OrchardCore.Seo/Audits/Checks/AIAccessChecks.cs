using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Seo.Audits.Checks;

/// <summary>
/// X01: AI search engines and the assistants people use may read the site.
/// </summary>
internal sealed class AICrawlersAllowedCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "ai.crawlers-allowed";
    public override SeoCheckCategory Category => SeoCheckCategory.AIAccess;
    public override SeoLens Lenses => SeoLens.Geo | SeoLens.Llmo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "robots.txt (RFC 9309); AI crawler documentation";
    public override string SourceUrl => "https://www.rfc-editor.org/rfc/rfc9309";
    public override LocalizedString Title => S["AI search may read the page"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if (!context.Properties.TryGetValue(SeoAuditProperties.AICrawlerSettings, out var value) || value is not AICrawlerSettings settings)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var blocked = new List<string>();

        if (settings.SearchPolicy == AICrawlerPolicy.Disallow)
        {
            blocked.Add(S["AI search crawlers"]);
        }

        if (settings.UserFetchPolicy == AICrawlerPolicy.Disallow)
        {
            blocked.Add(S["assistants that open pages for people"]);
        }

        var path = Uri.TryCreate(context.ExpectedUrl, UriKind.Absolute, out var uri) ? uri.AbsolutePath : null;
        var disallowedPath = path is null
            ? null
            : settings.DisallowedPaths?.FirstOrDefault(prefix => !string.IsNullOrEmpty(prefix) && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

        if (blocked.Count > 0)
        {
            return Done(SeoCheckResult.Fail(
                S["robots.txt blocks {0}.", string.Join(", ", blocked)],
                S["Blocked AI search engines cannot cite the site. If you want to be found in AI answers, allow search and user-fetch crawlers and block only training in the AI crawlers settings."]));
        }

        if (disallowedPath is not null)
        {
            return Done(SeoCheckResult.Warn(
                S["The page is under '{0}', which AI crawlers are asked not to read.", disallowedPath],
                S["Remove the path from the AI crawlers settings if this page should appear in AI answers."],
                0.2));
        }

        return Done(SeoCheckResult.Pass(S["AI search crawlers and assistants may read the page."]));
    }
}

/// <summary>
/// X02: the page has a Markdown version, and points to it.
/// </summary>
internal sealed class MarkdownVersionCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "ai.markdown";
    public override SeoCheckCategory Category => SeoCheckCategory.AIAccess;
    public override SeoLens Lenses => SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Info;
    public override string Source => "llms.txt proposal: Markdown versions of pages";
    public override string SourceUrl => "https://llmstxt.org/";
    public override LocalizedString Title => S["AI agents can read a Markdown version"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var enabled = context.Properties.TryGetValue(SeoAuditProperties.MarkdownPagesEnabled, out var value) && value is true;

        if (!enabled)
        {
            return Done(SeoCheckResult.Warn(
                S["The site serves no Markdown version of its pages."],
                S["Turn on 'Serve Markdown versions of pages' in the llms.txt settings, so AI agents read the content without the menus and scripts."],
                0));
        }

        return Done(context.Page.Alternates.Any(alternate => string.Equals(alternate.Type, "text/markdown", StringComparison.OrdinalIgnoreCase))
            ? SeoCheckResult.Pass(S["The page points to its Markdown version."])
            : SeoCheckResult.Warn(
                S["The page has a Markdown version but does not point to it."],
                S["Turn on 'Point pages to their Markdown version' in the llms.txt settings."],
                0.5));
    }
}

/// <summary>
/// X03: llms.txt lists the page.
/// </summary>
internal sealed class LlmsTxtListedCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "ai.llms-txt";
    public override SeoCheckCategory Category => SeoCheckCategory.AIAccess;
    public override SeoLens Lenses => SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Info;
    public override string Source => "llms.txt proposal";
    public override string SourceUrl => "https://llmstxt.org/";
    public override LocalizedString Title => S["llms.txt lists the page"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if (!context.Properties.TryGetValue(SeoAuditProperties.ListedInLlmsTxt, out var value) || value is not bool listed)
        {
            return Done(SeoCheckResult.Warn(
                S["The site serves no llms.txt."],
                S["Turn on llms.txt in the Advanced SEO settings and choose the content types it lists, so AI agents find the site's key pages."],
                0));
        }

        return Done(listed
            ? SeoCheckResult.Pass(S["llms.txt lists the page's content type."])
            : SeoCheckResult.Warn(
                S["llms.txt does not list pages of this content type."],
                S["Add the content type to the llms.txt settings if its pages should be offered to AI agents."],
                0.5));
    }
}
