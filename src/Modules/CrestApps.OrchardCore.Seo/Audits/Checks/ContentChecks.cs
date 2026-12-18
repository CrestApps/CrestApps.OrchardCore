using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Seo.Audits.Checks;

/// <summary>
/// C01: the title is there, of a length search results show whole, and starts with the keyphrase.
/// </summary>
internal sealed class TitleCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.title";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "Lighthouse: document-title; Google title links";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/title-link";
    public override LocalizedString Title => S["The title is clear and of the right length"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var title = context.Page.Title?.Trim();
        var thresholds = context.Thresholds;

        if (string.IsNullOrEmpty(title))
        {
            return Done(SeoCheckResult.Fail(
                S["The page has no title."],
                S["Give the page a title in its SEO settings. It is the link people click in search results."]));
        }

        var problems = new List<string>();

        if (title.Length < thresholds.MinimumTitleLength)
        {
            problems.Add(S["It is short ({0} characters); aim for {1} to {2}.", title.Length, thresholds.MinimumTitleLength, thresholds.MaximumTitleLength]);
        }
        else if (title.Length > thresholds.MaximumTitleLength)
        {
            problems.Add(S["It is long ({0} characters) and may be cut off; aim for {1} to {2}.", title.Length, thresholds.MinimumTitleLength, thresholds.MaximumTitleLength]);
        }

        if (!string.IsNullOrEmpty(context.FocusKeyphrase) && !ContainsPhrase(title, context.FocusKeyphrase))
        {
            problems.Add(S["It does not hold the focus keyphrase."]);
        }

        if (context.Properties.TryGetValue(SeoAuditProperties.DuplicateTitles, out var duplicates) && duplicates is int count && count > 0)
        {
            problems.Add(S.Plural(count, "Another page has the same title.", "{0} other pages have the same title."));
        }

        return Done(problems.Count == 0
            ? SeoCheckResult.Pass(S["The title is {0} characters long.", title.Length]).WithEvidence([title])
            : SeoCheckResult.Warn(
                string.Join(' ', problems),
                S["Write a unique title that says what the page offers, with the focus keyphrase near the start."],
                1 - (0.3 * problems.Count))
                .WithEvidence([title]));
    }
}

/// <summary>
/// C02: the meta description is there and of a length search results show whole.
/// </summary>
internal sealed class MetaDescriptionCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.meta-description";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Lighthouse: meta-description";
    public override string SourceUrl => "https://developer.chrome.com/docs/lighthouse/seo/meta-description";
    public override LocalizedString Title => S["The page has a meta description"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var description = context.Page.MetaDescription?.Trim();
        var thresholds = context.Thresholds;

        if (string.IsNullOrEmpty(description))
        {
            return Done(SeoCheckResult.Fail(
                S["The page has no meta description."],
                S["Write a meta description in the page's SEO settings: one or two sentences that make people want to open the page. Search engines often show it under the title."]));
        }

        var problems = new List<string>();

        if (description.Length < thresholds.MinimumDescriptionLength)
        {
            problems.Add(S["It is short ({0} characters); aim for {1} to {2}.", description.Length, thresholds.MinimumDescriptionLength, thresholds.MaximumDescriptionLength]);
        }
        else if (description.Length > thresholds.MaximumDescriptionLength)
        {
            problems.Add(S["It is long ({0} characters) and may be cut off; aim for {1} to {2}.", description.Length, thresholds.MinimumDescriptionLength, thresholds.MaximumDescriptionLength]);
        }

        if (!string.IsNullOrEmpty(context.FocusKeyphrase) && !ContainsPhrase(description, context.FocusKeyphrase))
        {
            problems.Add(S["It does not hold the focus keyphrase."]);
        }

        if (context.Properties.TryGetValue(SeoAuditProperties.DuplicateDescriptions, out var duplicates) && duplicates is int count && count > 0)
        {
            problems.Add(S.Plural(count, "Another page has the same description.", "{0} other pages have the same description."));
        }

        return Done(problems.Count == 0
            ? SeoCheckResult.Pass(S["The meta description is {0} characters long.", description.Length]).WithEvidence([description])
            : SeoCheckResult.Warn(string.Join(' ', problems), S["Write a unique description of {0} to {1} characters that holds the focus keyphrase.", thresholds.MinimumDescriptionLength, thresholds.MaximumDescriptionLength])
                .WithEvidence([description]));
    }
}

/// <summary>
/// C03: one main heading, and headings in order.
/// </summary>
internal sealed class HeadingStructureCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.headings";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Aeo | SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "WCAG 1.3.1 Info and relationships";
    public override string SourceUrl => "https://www.w3.org/WAI/tutorials/page-structure/headings/";
    public override LocalizedString Title => S["Headings are in order"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var headings = context.Page.Headings;
        var mainHeadings = headings.Count(heading => heading.Level == 1);
        var problems = new List<string>();

        if (mainHeadings == 0)
        {
            problems.Add(S["The page has no main heading (h1)."]);
        }
        else if (mainHeadings > 1)
        {
            problems.Add(S["The page has {0} main headings (h1).", mainHeadings]);
        }

        var skipped = new List<string>();

        for (var index = 1; index < headings.Count; index++)
        {
            if (headings[index].Level > headings[index - 1].Level + 1)
            {
                skipped.Add($"h{headings[index - 1].Level} → h{headings[index].Level}: {headings[index].Text}");
            }
        }

        if (skipped.Count > 0)
        {
            problems.Add(S.Plural(skipped.Count, "A heading skips a level.", "{0} headings skip a level."));
        }

        return Done(problems.Count == 0
            ? SeoCheckResult.Pass(S["The page has one main heading and its headings are in order."])
            : SeoCheckResult.Warn(
                string.Join(' ', problems),
                S["Give the page one h1 that states its topic, and nest subheadings in order (h2, then h3) so readers and AI models can follow its outline."],
                mainHeadings == 1 ? 0.7 : 0.3)
                .WithEvidence(skipped));
    }
}

/// <summary>
/// C04: the focus keyphrase is where readers and search engines look first.
/// </summary>
internal sealed class KeyphrasePlacementCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.keyphrase-placement";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "On-page SEO practice";
    public override LocalizedString Title => S["The focus keyphrase is in the right places"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if (string.IsNullOrWhiteSpace(context.FocusKeyphrase))
        {
            return Done(SeoCheckResult.Warn(
                S["The page has no focus keyphrase."],
                S["Add the Search Optimization part to the content type and give the page the phrase people search for, so the audit can check it is used."],
                0.5));
        }

        var keyphrase = context.FocusKeyphrase;
        var missing = new List<string>();

        if (!context.Page.Headings.Any(heading => heading.Level == 1 && ContainsPhrase(heading.Text, keyphrase)))
        {
            missing.Add(S["the main heading"]);
        }

        var firstParagraph = context.Page.Blocks.FirstOrDefault(block => block.Kind == "p")?.Text;

        if (!ContainsPhrase(firstParagraph, keyphrase))
        {
            missing.Add(S["the first paragraph"]);
        }

        if (!context.Page.Headings.Any(heading => heading.Level > 1 && ContainsPhrase(heading.Text, keyphrase)))
        {
            missing.Add(S["a subheading"]);
        }

        var slug = Uri.TryCreate(context.ExpectedUrl, UriKind.Absolute, out var uri)
            ? Uri.UnescapeDataString(uri.AbsolutePath).Replace('-', ' ').Replace('/', ' ')
            : null;

        if (!ContainsPhrase(slug, keyphrase))
        {
            missing.Add(S["the URL"]);
        }

        return Done(missing.Count == 0
            ? SeoCheckResult.Pass(S["The focus keyphrase is in the main heading, the first paragraph, a subheading and the URL."])
            : SeoCheckResult.Warn(
                S["The focus keyphrase is missing from: {0}.", string.Join(", ", missing)],
                S["Use the focus keyphrase, or a close variant, in the main heading, the first paragraph, at least one subheading and the URL."],
                1 - (missing.Count / 4.0)));
    }
}

/// <summary>
/// C05: the focus keyphrase is used, but not stuffed.
/// </summary>
internal sealed class KeyphraseDensityCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.keyphrase-density";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "Google spam policies: keyword stuffing";
    public override string SourceUrl => "https://developers.google.com/search/docs/essentials/spam-policies#keyword-stuffing";
    public override LocalizedString Title => S["The focus keyphrase is not overused"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var words = context.Statistics?.Words ?? 0;

        if (string.IsNullOrWhiteSpace(context.FocusKeyphrase) || words < 100)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var uses = CountPhrase(context.Page.Text, context.FocusKeyphrase);
        var phraseWords = Math.Max(1, TextStatistics.CountWords(context.FocusKeyphrase));
        var density = Math.Round(100.0 * uses * phraseWords / words, 1);

        if (density > 3)
        {
            return Done(SeoCheckResult.Fail(
                S["The focus keyphrase makes up {0}% of the text ({1} uses).", density, uses],
                S["Repeating a phrase too often reads as keyword stuffing, which search engines penalize and generative engines rank lower. Use synonyms and write for people."]));
        }

        if (density < 0.5)
        {
            return Done(SeoCheckResult.Warn(
                S["The focus keyphrase makes up {0}% of the text ({1} uses).", density, uses],
                S["Use the focus keyphrase a few more times where it reads naturally; aim for 0.5% to 3%."],
                0.6));
        }

        return Done(SeoCheckResult.Pass(S["The focus keyphrase makes up {0}% of the text ({1} uses).", density, uses]));
    }
}

/// <summary>
/// C06: the page has enough text to be useful.
/// </summary>
internal sealed class ContentLengthCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.length";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Google helpful content guidance";
    public override string SourceUrl => "https://developers.google.com/search/docs/fundamentals/creating-helpful-content";
    public override LocalizedString Title => S["The page has enough text"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var words = context.Statistics?.Words ?? 0;
        var minimum = context.Cornerstone ? context.Thresholds.MinimumCornerstoneWords : context.Thresholds.MinimumWords;

        if (words >= minimum)
        {
            return Done(SeoCheckResult.Pass(S["The page has {0} words.", words]));
        }

        return Done(SeoCheckResult.Warn(
            S["The page has {0} words; pages like it usually need at least {1}.", words, minimum],
            S["Cover the topic fully: answer the questions a reader would have, with examples and details. Do not add words for their own sake."],
            Math.Clamp((double)words / minimum, 0, 0.9)));
    }
}

/// <summary>
/// C07: no long stretch of text without a subheading.
/// </summary>
internal sealed class SectionLengthCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.section-length";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Aeo | SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Readability practice";
    public override LocalizedString Title => S["The text is broken up by subheadings"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var maximum = context.Thresholds.MaximumSectionWords;
        var longSections = GetSections(context.Page)
            .Where(section => section.Words > maximum)
            .Select(section => section.HeadingIndex >= 0 && section.HeadingIndex < context.Page.Headings.Count
                ? $"{context.Page.Headings[section.HeadingIndex].Text} ({section.Words})"
                : $"({section.Words})")
            .ToList();

        return Done(longSections.Count == 0
            ? SeoCheckResult.Pass(S["No section runs longer than {0} words.", maximum])
            : SeoCheckResult.Warn(
                S.Plural(longSections.Count, "One section runs longer than {1} words without a subheading.", "{0} sections run longer than {1} words without a subheading.", longSections.Count, maximum),
                S["Split long sections with subheadings that say what each part covers. Readers scan, and AI systems quote passages that stand under a clear heading."])
                .WithEvidence(longSections));
    }
}

/// <summary>
/// C08: the text is easy to read.
/// </summary>
internal sealed class ReadabilityCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.readability";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Geo | SeoLens.Aeo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Flesch Reading Ease (Flesch, 1948); Flesch–Kincaid grade (Kincaid et al., 1975)";
    public override string SourceUrl => "https://en.wikipedia.org/wiki/Flesch%E2%80%93Kincaid_readability_tests";
    public override LocalizedString Title => S["The text is easy to read"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var statistics = context.Statistics;

        if (statistics?.ReadingEase is not { } ease)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var longShare = statistics.Sentences == 0 ? 0 : 100.0 * statistics.LongSentences / statistics.Sentences;
        var problems = new List<string>();

        if (ease < context.Thresholds.MinimumReadingEase)
        {
            problems.Add(S["The reading ease is {0} (grade {1}); aim for {2} or more.", ease, statistics.GradeLevel, context.Thresholds.MinimumReadingEase]);
        }

        if (longShare > 25)
        {
            problems.Add(S["{0}% of the sentences have more than 20 words; aim for at most 25%.", Math.Round(longShare)]);
        }

        return Done(problems.Count == 0
            ? SeoCheckResult.Pass(S["The reading ease is {0} (grade {1}).", ease, statistics.GradeLevel])
            : SeoCheckResult.Warn(
                string.Join(' ', problems),
                S["Use shorter sentences and everyday words. Clear, fluent text is easier to rank, to quote and to answer from."],
                problems.Count == 1 ? 0.6 : 0.3));
    }
}

/// <summary>
/// C09: the page links to other pages of the site.
/// </summary>
internal sealed class InternalLinksCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.internal-links";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Google link best practices";
    public override string SourceUrl => "https://developers.google.com/search/docs/crawling-indexing/links-crawlable";
    public override LocalizedString Title => S["The content links to related pages"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var internalLinks = context.Page.Links.Count(link => link.InMainContent && link.Internal && link.Url is not null);

        return Done(internalLinks > 0
            ? SeoCheckResult.Pass(S.Plural(internalLinks, "The content links to one page of the site.", "The content links to {0} pages of the site."))
            : SeoCheckResult.Warn(
                S["The content links to no other page of the site."],
                S["Link to related pages of the site from the text, with link text that names them. Links help search engines and AI crawlers find and understand your pages."],
                0.3));
    }
}

/// <summary>
/// C10: the page carries Open Graph and Twitter card tags, so shared links show a title, a description and an image.
/// </summary>
internal sealed class SocialCardsCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "content.social-cards";
    public override SeoCheckCategory Category => SeoCheckCategory.Content;
    public override SeoLens Lenses => SeoLens.Seo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "The Open Graph protocol";
    public override string SourceUrl => "https://ogp.me/";
    public override LocalizedString Title => S["Shared links have a preview"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var tags = context.Page.SocialTags;
        var missing = new[] { "og:title", "og:description", "og:image" }
            .Where(name => !tags.TryGetValue(name, out var value) || string.IsNullOrWhiteSpace(value))
            .ToList();

        return Done(missing.Count == 0
            ? SeoCheckResult.Pass(S["The page has an Open Graph title, description and image."])
            : SeoCheckResult.Warn(
                S["The page has no {0}.", string.Join(", ", missing)],
                S["Fill in the Open Graph settings of the page's SEO part, with an image of at least 1200 × 630 pixels, so links shared on social networks and in chats show a preview."],
                1 - (missing.Count / 3.0)));
    }
}
