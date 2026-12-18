using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Seo.Audits.Checks;

/// <summary>
/// G01: the text cites its sources with links to other sites.
/// </summary>
internal sealed class CitesSourcesCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "generative.cites-sources";
    public override SeoCheckCategory Category => SeoCheckCategory.Generative;
    public override SeoLens Lenses => SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "GEO: Generative Engine Optimization (Aggarwal et al., KDD 2024): cite sources";
    public override string SourceUrl => "https://arxiv.org/abs/2311.09735";
    public override LocalizedString Title => S["The text cites its sources"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if ((context.Statistics?.Words ?? 0) < 300)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var sources = context.Page.Links
            .Where(link => link.InMainContent && !link.Internal && link.Url is not null)
            .Select(link => Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) ? uri.Host : null)
            .Where(host => host is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Done(sources.Count > 0
            ? SeoCheckResult.Pass(S.Plural(sources.Count, "The text links to one other site.", "The text links to {0} other sites.")).WithEvidence(sources)
            : SeoCheckResult.Warn(
                S["The text cites no source on another site."],
                S["Link the claims and figures of the text to their sources. In the GEO study, citing sources was among the changes that most raised how often generative engines showed a page."],
                0.3));
    }
}

/// <summary>
/// G02: the text gives figures, with a source nearby.
/// </summary>
internal sealed partial class StatisticsCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "generative.statistics";
    public override SeoCheckCategory Category => SeoCheckCategory.Generative;
    public override SeoLens Lenses => SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "GEO: Generative Engine Optimization (Aggarwal et al., KDD 2024): statistics addition";
    public override string SourceUrl => "https://arxiv.org/abs/2311.09735";
    public override LocalizedString Title => S["The text gives concrete figures"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if ((context.Statistics?.Words ?? 0) < 300)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var figures = context.Page.Blocks.Count(block => FigurePattern().IsMatch(block.Text));

        return Done(figures > 0
            ? SeoCheckResult.Pass(S.Plural(figures, "One paragraph gives figures.", "{0} paragraphs give figures."))
            : SeoCheckResult.Warn(
                S["The text gives no figures, such as percentages, amounts or counts."],
                S["Where it is true and useful, back claims with figures and name their source. Do not invent numbers."],
                0.5));
    }

    [GeneratedRegex(@"\d+(?:[.,]\d+)?\s?(?:%|percent|per cent|million|billion|thousand|x\b)|[$€£¥]\s?\d|\b\d{2,}\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FigurePattern();
}

/// <summary>
/// G03: quotations are attributed.
/// </summary>
internal sealed class QuotationsCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "generative.quotations";
    public override SeoCheckCategory Category => SeoCheckCategory.Generative;
    public override SeoLens Lenses => SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Info;
    public override string Source => "GEO: Generative Engine Optimization (Aggarwal et al., KDD 2024): quotation addition";
    public override string SourceUrl => "https://arxiv.org/abs/2311.09735";
    public override LocalizedString Title => S["The text quotes people"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if ((context.Statistics?.Words ?? 0) < 500)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var quotes = context.Page.Blocks.Count(block => block.Kind == "blockquote");

        return Done(quotes > 0
            ? SeoCheckResult.Pass(S.Plural(quotes, "The text has one quotation.", "The text has {0} quotations."))
            : SeoCheckResult.Warn(
                S["The text has no quotation."],
                S["Where it fits, quote an expert or a customer by name. Attributed quotations make a page more likely to be cited."],
                0.5));
    }
}

/// <summary>
/// G04: each section stands on its own, so it can be quoted without the rest.
/// </summary>
internal sealed partial class SelfContainedSectionsCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "generative.self-contained";
    public override SeoCheckCategory Category => SeoCheckCategory.Generative;
    public override SeoLens Lenses => SeoLens.Geo | SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Retrieval chunking practice";
    public override LocalizedString Title => S["Sections stand on their own"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var references = context.Page.Blocks
            .Where(block => BackReferencePattern().IsMatch(block.Text))
            .Select(block => BackReferencePattern().Match(block.Text).Value)
            .ToList();

        if (context.Page.Blocks.Count == 0)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        return Done(references.Count == 0
            ? SeoCheckResult.Pass(S["No section depends on an earlier one."])
            : SeoCheckResult.Warn(
                S.Plural(references.Count, "One paragraph refers back to another part of the page.", "{0} paragraphs refer back to other parts of the page."),
                S["AI systems quote sections on their own. Name the thing again instead of writing 'as mentioned above' or 'see below'."],
                0.6)
                .WithEvidence(references));
    }

    [GeneratedRegex(@"\b(as (mentioned|noted|discussed|explained|described|stated|shown) (above|below|earlier|before|previously)|see (above|below)|the above|mentioned above|aforementioned)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex BackReferencePattern();
}

/// <summary>
/// G05: an article shows its date.
/// </summary>
internal sealed class DateShownCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "generative.dates";
    public override SeoCheckCategory Category => SeoCheckCategory.Generative;
    public override SeoLens Lenses => SeoLens.Geo | SeoLens.Llmo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Google: Article structured data (datePublished, dateModified)";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/publication-dates";
    public override LocalizedString Title => S["Articles show when they were written"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var nodes = GetJsonLdNodes(context.Page, out _);
        var entity = FindMainEntity(context, nodes);

        if (entity is null || !ArticleTypes.Contains(JsonLd.GetType(entity) ?? string.Empty))
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var published = entity.ContainsKey("datePublished");
        var modified = entity.ContainsKey("dateModified");

        return Done(published && modified
            ? SeoCheckResult.Pass(S["The article gives when it was published and last changed."])
            : SeoCheckResult.Warn(
                S["The article does not give {0}.", published ? "dateModified" : modified ? "datePublished" : "datePublished, dateModified"],
                S["Map 'datePublished' and 'dateModified' in the Schema.org part settings, and show the date on the page. Search and AI engines prefer content they know is current."],
                published || modified ? 0.5 : 0));
    }
}
