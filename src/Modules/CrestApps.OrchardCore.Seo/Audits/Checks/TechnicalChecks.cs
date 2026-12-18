using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Seo.Audits.Checks;

/// <summary>
/// T01: the page answers 200 at its URL.
/// </summary>
internal sealed class HttpStatusCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.http-status";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.All;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Critical;
    public override string Source => "Lighthouse: http-status-code";
    public override string SourceUrl => "https://developer.chrome.com/docs/lighthouse/seo/http-status-code";
    public override LocalizedString Title => S["The page loads"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var status = context.Page.StatusCode;

        if (status == 200)
        {
            return Done(SeoCheckResult.Pass(S["The page answers with status 200."]));
        }

        if (status == 0)
        {
            return Done(SeoCheckResult.Fail(
                S["The page could not be loaded."],
                S["Check that the site's base URL in the general settings is the address the site is served at."]));
        }

        return Done(SeoCheckResult.Fail(
            S["The page answers with status {0}.", status],
            S["Search engines and AI crawlers only keep pages that answer with status 200. Check that the page is published and that nothing redirects or blocks it."]));
    }
}

/// <summary>
/// T02: search engines may index the page.
/// </summary>
internal sealed class IndexableCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.indexable";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.All;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Critical;
    public override string Source => "Lighthouse: is-crawlable";
    public override string SourceUrl => "https://developer.chrome.com/docs/lighthouse/seo/is-crawlable";
    public override LocalizedString Title => S["Search engines may index the page"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        context.Page.Headers.TryGetValue("X-Robots-Tag", out var header);

        if (HasNoIndex(context.Page.MetaRobots) || HasNoIndex(header))
        {
            return Done(SeoCheckResult.Fail(
                S["The page asks search engines not to index it."],
                S["Remove 'noindex' from the page's SEO settings if the page should be found."])
                .WithEvidence([context.Page.MetaRobots, header]));
        }

        return Done(SeoCheckResult.Pass(S["Search engines may index the page."]));
    }

    internal static bool HasNoIndex(string directives)
        => !string.IsNullOrEmpty(directives) &&
            directives.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Any(directive => directive.Equals("noindex", StringComparison.OrdinalIgnoreCase) || directive.Equals("none", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// T04: the page names its canonical URL, an absolute URL on the same site.
/// </summary>
internal sealed class CanonicalCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.canonical";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "Lighthouse: canonical";
    public override string SourceUrl => "https://developer.chrome.com/docs/lighthouse/seo/canonical";
    public override LocalizedString Title => S["The page names its canonical URL"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var canonical = context.Page.Canonical;

        if (string.IsNullOrWhiteSpace(canonical))
        {
            return Done(SeoCheckResult.Warn(
                S["The page has no canonical link."],
                S["Turn on the SEO part's canonical URL, or let the theme write one, so search engines know which URL to show when a page is reachable at several."]));
        }

        if (!Uri.TryCreate(canonical, UriKind.Absolute, out var canonicalUri))
        {
            return Done(SeoCheckResult.Fail(
                S["The canonical URL is not an absolute URL."],
                S["Write the canonical URL with its scheme and host, such as https://example.com/page."])
                .WithEvidence([canonical]));
        }

        if (Uri.TryCreate(context.BaseUrl, UriKind.Absolute, out var baseUri) &&
            !string.Equals(canonicalUri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase))
        {
            return Done(SeoCheckResult.Warn(
                S["The canonical URL points to another site."],
                S["This tells search engines to show the other site's page instead of this one. Make sure that is intended."])
                .WithEvidence([canonical]));
        }

        return Done(SeoCheckResult.Pass(S["The page names its canonical URL."]).WithEvidence([canonical]));
    }
}

/// <summary>
/// T07: links can be followed by crawlers.
/// </summary>
internal sealed class CrawlableLinksCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.crawlable-links";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Lighthouse: crawlable-anchors";
    public override string SourceUrl => "https://developer.chrome.com/docs/lighthouse/seo/crawlable-anchors";
    public override LocalizedString Title => S["Links can be followed"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var broken = context.Page.Links
            .Where(link => link.InMainContent && IsUncrawlable(link.Href))
            .Select(link => string.IsNullOrWhiteSpace(link.Text) ? link.Href : $"{link.Text} ({link.Href})")
            .ToList();

        if (broken.Count == 0)
        {
            return Done(SeoCheckResult.Pass(S["Every link of the content has an address crawlers can follow."]));
        }

        return Done(SeoCheckResult.Fail(
            S.Plural(broken.Count, "One link of the content has no address crawlers can follow.", "{0} links of the content have no address crawlers can follow."),
            S["Give each link a real URL in its href, not 'javascript:' or an empty value."])
            .WithEvidence(broken));
    }

    internal static bool IsUncrawlable(string href)
        => string.IsNullOrWhiteSpace(href) ||
            href.TrimStart().StartsWith("javascript:", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// T08: link text says where the link goes.
/// </summary>
internal sealed class LinkTextCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    private static readonly HashSet<string> _vague = new(StringComparer.OrdinalIgnoreCase)
    {
        "click here", "click this", "here", "read more", "more", "learn more", "go", "this", "link", "start", "right here", "continue", "this page",
    };

    public override string Id => "technical.link-text";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Lighthouse: link-text";
    public override string SourceUrl => "https://developer.chrome.com/docs/lighthouse/seo/link-text";
    public override LocalizedString Title => S["Link text is descriptive"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var vague = context.Page.Links
            .Where(link => link.InMainContent && !string.IsNullOrWhiteSpace(link.Text) && _vague.Contains(Fold(link.Text)))
            .Select(link => link.Text)
            .ToList();

        if (vague.Count == 0)
        {
            return Done(SeoCheckResult.Pass(S["The links of the content say where they go."]));
        }

        return Done(SeoCheckResult.Warn(
            S.Plural(vague.Count, "One link says only something like 'click here'.", "{0} links say only something like 'click here'."),
            S["Write link text that names what the link opens, such as 'our shipping rates' instead of 'click here'."])
            .WithEvidence(vague));
    }
}

/// <summary>
/// T09: images of the content have alternative text.
/// </summary>
internal sealed class ImageAltCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.image-alt";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Google Images best practices";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/google-images";
    public override LocalizedString Title => S["Images are described"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var images = context.Page.Images.Where(image => !image.Decorative).ToList();

        if (images.Count == 0)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var missing = images.Where(image => string.IsNullOrWhiteSpace(image.Alt)).Select(image => image.Source).ToList();

        if (missing.Count == 0)
        {
            return Done(SeoCheckResult.Pass(S["Every image of the content has alternative text."]));
        }

        var score = 1 - ((double)missing.Count / images.Count);

        return Done(SeoCheckResult.Warn(
            S.Plural(missing.Count, "One image has no alternative text.", "{0} images have no alternative text."),
            S["Describe each image in its alternative text, so search engines, AI models and screen readers know what it shows. Mark purely decorative images with an empty alternative text."],
            score)
            .WithEvidence(missing));
    }
}

/// <summary>
/// T10: the page sets a viewport for phones.
/// </summary>
internal sealed class ViewportCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.viewport";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Seo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "Lighthouse: viewport";
    public override string SourceUrl => "https://developer.chrome.com/docs/lighthouse/pwa/viewport";
    public override LocalizedString Title => S["The page fits phones"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
        => Done(string.IsNullOrWhiteSpace(context.Page.Viewport) || !context.Page.Viewport.Contains("width", StringComparison.OrdinalIgnoreCase)
            ? SeoCheckResult.Fail(
                S["The page has no viewport meta element."],
                S["Add <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"> to the theme's layout. Search engines index the phone version of pages."])
            : SeoCheckResult.Pass(S["The page sets a viewport for phones."]));
}

/// <summary>
/// T11: the page declares its language, and it is the item's.
/// </summary>
internal sealed class HtmlLanguageCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.html-lang";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "WCAG 3.1.1 Language of page";
    public override string SourceUrl => "https://www.w3.org/WAI/WCAG22/Understanding/language-of-page";
    public override LocalizedString Title => S["The page declares its language"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var language = context.Page.Language;

        if (string.IsNullOrWhiteSpace(language))
        {
            return Done(SeoCheckResult.Fail(
                S["The html element has no lang attribute."],
                S["Set the lang attribute of the theme's html element to the page's language."]));
        }

        if (!string.IsNullOrEmpty(context.Culture) &&
            !language.StartsWith(context.Culture.Split('-')[0], StringComparison.OrdinalIgnoreCase))
        {
            return Done(SeoCheckResult.Warn(
                S["The page says it is in '{0}' but the content item is in '{1}'.", language, context.Culture],
                S["Make the theme write the culture of the content item in the html element's lang attribute."]));
        }

        return Done(SeoCheckResult.Pass(S["The page declares its language: {0}.", language]));
    }
}

/// <summary>
/// T12: the URL is short, lower case and uses hyphens.
/// </summary>
internal sealed partial class UrlSlugCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.url-slug";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Seo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Info;
    public override string Source => "Google URL structure guidelines";
    public override string SourceUrl => "https://developers.google.com/search/docs/crawling-indexing/url-structure";
    public override LocalizedString Title => S["The URL is readable"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if (!Uri.TryCreate(context.ExpectedUrl ?? context.Page.Url, UriKind.Absolute, out var uri))
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        var problems = new List<string>();

        if (path.Length > 100)
        {
            problems.Add(S["It is longer than 100 characters."]);
        }

        if (path.Any(char.IsUpper))
        {
            problems.Add(S["It has capital letters."]);
        }

        if (path.Contains('_') || path.Contains(' '))
        {
            problems.Add(S["It separates words with underscores or spaces instead of hyphens."]);
        }

        if (IdLikePattern().IsMatch(path))
        {
            problems.Add(S["It holds an id instead of words."]);
        }

        return Done(problems.Count == 0
            ? SeoCheckResult.Pass(S["The URL is short and readable."])
            : SeoCheckResult.Warn(
                string.Join(' ', problems),
                S["Use a short, lower case URL with words separated by hyphens, such as /guides/choosing-a-plan. Add a redirect from the old URL when you change it."])
                .WithEvidence([path]));
    }

    [GeneratedRegex("[0-9a-z]{20,}", RegexOptions.CultureInvariant)]
    private static partial Regex IdLikePattern();
}

/// <summary>
/// T13: the page is served over HTTPS and loads nothing over plain HTTP.
/// </summary>
internal sealed class HttpsCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.https";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Seo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "Google page experience";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/page-experience";
    public override LocalizedString Title => S["The page is secure"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var url = context.ExpectedUrl ?? context.Page.Url;

        if (url is null || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback)
            {
                return Done(SeoCheckResult.NotApplicable);
            }

            return Done(SeoCheckResult.Fail(
                S["The page is served over plain HTTP."],
                S["Serve the site over HTTPS and set the base URL in the general settings to its https:// address."]));
        }

        if (context.Page.InsecureResources.Count > 0)
        {
            return Done(SeoCheckResult.Warn(
                S.Plural(context.Page.InsecureResources.Count, "The page loads one resource over plain HTTP.", "The page loads {0} resources over plain HTTP."),
                S["Load every image, script and style sheet over HTTPS."])
                .WithEvidence(context.Page.InsecureResources));
        }

        return Done(SeoCheckResult.Pass(S["The page is served over HTTPS."]));
    }
}

/// <summary>
/// T14: the main text is in the HTML the server sends, so crawlers that run no script read it.
/// </summary>
internal sealed class ServerRenderedTextCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "technical.server-text";
    public override SeoCheckCategory Category => SeoCheckCategory.Technical;
    public override SeoLens Lenses => SeoLens.Llmo | SeoLens.Geo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "AI crawlers do not run JavaScript";
    public override string SourceUrl => "https://vercel.com/blog/the-rise-of-the-ai-crawler";
    public override LocalizedString Title => S["The text is in the page's HTML"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if (context.Page.StatusCode != 200)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var words = context.Statistics?.Words ?? 0;

        return Done(words >= 50
            ? SeoCheckResult.Pass(S["The page's HTML holds {0} words of text.", words])
            : SeoCheckResult.Fail(
                S["The page's HTML holds almost no text ({0} words).", words],
                S["Most AI crawlers read the HTML the server sends and run no script. Render the content on the server rather than loading it with JavaScript."]));
    }
}
