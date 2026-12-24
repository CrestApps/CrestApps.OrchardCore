using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Seo.SchemaOrg;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Seo.Audits.Checks;

/// <summary>
/// S01: the page's JSON-LD parses and describes the page.
/// </summary>
internal sealed class StructuredDataValidCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "structured-data.valid";
    public override SeoCheckCategory Category => SeoCheckCategory.StructuredData;
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Aio | SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "schema.org; Google structured data guidelines";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data";
    public override LocalizedString Title => S["The page describes itself with structured data"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var nodes = GetJsonLdNodes(context.Page, out var valid);

        if (!valid)
        {
            return Done(SeoCheckResult.Fail(
                S["A JSON-LD script of the page is not valid JSON."],
                S["Fix the JSON-LD a theme or an editor wrote by hand; search engines ignore a script they cannot parse."]));
        }

        if (nodes.Count == 0)
        {
            return Done(SeoCheckResult.Fail(
                S["The page has no structured data."],
                S["Turn on structured data in the Advanced SEO settings and give the content type a schema.org type, so search engines and AI models know what the page is about."]));
        }

        if (FindMainEntity(context, nodes) is null)
        {
            return Done(SeoCheckResult.Warn(
                S["The structured data describes the site but not this page's content."],
                S["Give the content type a schema.org type, such as Article, Product or Event, in its Schema.org part settings."]));
        }

        return Done(SeoCheckResult.Pass(S["The page has structured data: {0}.", string.Join(", ", nodes.Select(JsonLd.GetType).Where(type => type is not null).Distinct())]));
    }
}

/// <summary>
/// S02 and S03: the main entity has the properties search engines require and recommend for its type.
/// </summary>
internal abstract class SchemaPropertiesCheckBase(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override SeoCheckCategory Category => SeoCheckCategory.StructuredData;
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/structured-data/search-gallery";

    protected abstract SchemaOrgPropertyLevel Level { get; }

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var nodes = GetJsonLdNodes(context.Page, out _);
        var entity = FindMainEntity(context, nodes);
        var type = entity is null ? null : JsonLd.GetType(entity);

        if (type is null || SchemaOrgVocabulary.GetType(type) is null)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var expected = SchemaOrgVocabulary.GetProperties(type).Where(property => property.Level == Level).ToList();

        if (expected.Count == 0)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var missing = expected.Where(property => !HasValue(entity, property.Name, nodes)).Select(property => property.Name).ToList();

        if (missing.Count == 0)
        {
            return Done(SeoCheckResult.Pass(S["The {0} has every property it needs here.", type]));
        }

        return Done(Missing(type, missing, 1 - ((double)missing.Count / expected.Count)));
    }

    protected abstract SeoCheckResult Missing(string type, IList<string> missing, double score);

    /// <summary>
    /// Decides whether a node has a value at a dotted path, following references to other nodes of the graph.
    /// </summary>
    internal static bool HasValue(JsonObject node, string path, IReadOnlyCollection<JsonObject> nodes)
    {
        JsonNode current = node;

        foreach (var name in path.Split('.'))
        {
            if (current is JsonArray array)
            {
                current = array.FirstOrDefault();
            }

            if (current is JsonObject reference && reference.Count == 1 && JsonLd.GetString(reference, StructuredDataConstants.Keywords.Id) is { } id)
            {
                current = nodes.FirstOrDefault(candidate => JsonLd.GetString(candidate, StructuredDataConstants.Keywords.Id) == id) ?? current;
            }

            if (current is not JsonObject obj || !obj.TryGetPropertyValue(name, out current) || current is null)
            {
                return false;
            }
        }

        return current switch
        {
            JsonValue value => !string.IsNullOrWhiteSpace(value.ToString()),
            JsonArray array => array.Count > 0,
            JsonObject obj => obj.Count > 0,
            _ => false,
        };
    }
}

/// <summary>
/// S02: the main entity has the properties search engines require.
/// </summary>
internal sealed class SchemaRequiredPropertiesCheck(IStringLocalizer<SeoCheckBase> S) : SchemaPropertiesCheckBase(S)
{
    public override string Id => "structured-data.required";
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "Google rich results: required properties";
    public override LocalizedString Title => S["Structured data has its required properties"];

    protected override SchemaOrgPropertyLevel Level => SchemaOrgPropertyLevel.Required;

    protected override SeoCheckResult Missing(string type, IList<string> missing, double score)
        => SeoCheckResult.Fail(
            S["The {0} lacks properties search engines require: {1}.", type, string.Join(", ", missing)],
            S["Map these properties in the content type's Schema.org part settings. Without them the page cannot get a rich result."])
            .WithEvidence(missing);
}

/// <summary>
/// S03: the main entity has the properties search engines recommend.
/// </summary>
internal sealed class SchemaRecommendedPropertiesCheck(IStringLocalizer<SeoCheckBase> S) : SchemaPropertiesCheckBase(S)
{
    public override string Id => "structured-data.recommended";
    public override SeoLens Lenses => SeoLens.Seo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Google rich results: recommended properties";
    public override LocalizedString Title => S["Structured data has its recommended properties"];

    protected override SchemaOrgPropertyLevel Level => SchemaOrgPropertyLevel.Recommended;

    protected override SeoCheckResult Missing(string type, IList<string> missing, double score)
        => SeoCheckResult.Warn(
            S["The {0} lacks recommended properties: {1}.", type, string.Join(", ", missing)],
            S["Map these properties in the content type's Schema.org part settings when the content has them."],
            score)
            .WithEvidence(missing);
}

/// <summary>
/// S04: the site says who publishes it, with a logo and its profiles elsewhere.
/// </summary>
internal sealed class PublisherCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "structured-data.publisher";
    public override SeoCheckCategory Category => SeoCheckCategory.StructuredData;
    public override SeoLens Lenses => SeoLens.Llmo | SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Google: Organization structured data";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/structured-data/organization";
    public override LocalizedString Title => S["The publisher is described"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var nodes = GetJsonLdNodes(context.Page, out _);
        var publisher = nodes.FirstOrDefault(node => JsonLd.GetType(node) is "Organization" or "Person" &&
            (JsonLd.GetString(node, StructuredDataConstants.Keywords.Id)?.EndsWith("#publisher", StringComparison.Ordinal) ?? false))
            ?? nodes.FirstOrDefault(node => JsonLd.GetType(node) == "Organization");

        if (publisher is null)
        {
            return Done(SeoCheckResult.Fail(
                S["The structured data does not say who publishes the site."],
                S["Choose the publisher in the Advanced SEO structured data settings, so search engines and AI models connect the site to its organization."]));
        }

        var missing = new List<string>();

        if (!publisher.ContainsKey("logo") && !publisher.ContainsKey("image"))
        {
            missing.Add("logo");
        }

        if (!publisher.ContainsKey("sameAs"))
        {
            missing.Add("sameAs");
        }

        return Done(missing.Count == 0
            ? SeoCheckResult.Pass(S["The publisher is described with a logo and its profiles."])
            : SeoCheckResult.Warn(
                S["The publisher has no {0}.", string.Join(", ", missing)],
                S["Add the publisher's logo and the URLs of its profiles on other sites (such as LinkedIn or Wikipedia) in the Advanced SEO structured data settings. They help AI models recognize who you are."],
                0.5));
    }
}

/// <summary>
/// S05: the page has a breadcrumb trail.
/// </summary>
internal sealed class BreadcrumbCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "structured-data.breadcrumbs";
    public override SeoCheckCategory Category => SeoCheckCategory.StructuredData;
    public override SeoLens Lenses => SeoLens.Seo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Google: Breadcrumb structured data";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/structured-data/breadcrumb";
    public override LocalizedString Title => S["The page has breadcrumbs"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if (Uri.TryCreate(context.ExpectedUrl, UriKind.Absolute, out var uri) && uri.AbsolutePath.Trim('/').Length == 0)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var nodes = GetJsonLdNodes(context.Page, out _);

        return Done(nodes.Any(node => JsonLd.GetType(node) == "BreadcrumbList")
            ? SeoCheckResult.Pass(S["The page has a breadcrumb trail."])
            : SeoCheckResult.Warn(
                S["The page has no breadcrumb trail in its structured data."],
                S["Turn on 'Describe breadcrumbs' in the Advanced SEO structured data settings, with Autoroute paths that follow the site's sections."],
                0));
    }
}

/// <summary>
/// S06: an article names its author.
/// </summary>
internal sealed class AuthorCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "structured-data.author";
    public override SeoCheckCategory Category => SeoCheckCategory.StructuredData;
    public override SeoLens Lenses => SeoLens.Geo | SeoLens.Llmo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Google: Article structured data; E-E-A-T";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/structured-data/article";
    public override LocalizedString Title => S["Articles name their author"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var nodes = GetJsonLdNodes(context.Page, out _);
        var entity = FindMainEntity(context, nodes);

        if (entity is null || !ArticleTypes.Contains(JsonLd.GetType(entity) ?? string.Empty))
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        return Done(SchemaPropertiesCheckBase.HasValue(entity, "author.name", nodes)
            ? SeoCheckResult.Pass(S["The article names its author."])
            : SeoCheckResult.Fail(
                S["The article does not name its author."],
                S["Map the 'author' property in the Schema.org part settings. Generative engines and search engines trust content whose author they can see."]));
    }
}

/// <summary>
/// S07: the structured data says the same as the page.
/// </summary>
internal sealed class StructuredDataMatchesCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "structured-data.matches-page";
    public override SeoCheckCategory Category => SeoCheckCategory.StructuredData;
    public override SeoLens Lenses => SeoLens.Seo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "Google structured data general guidelines";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/structured-data/sd-policies";
    public override LocalizedString Title => S["Structured data matches the page"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var nodes = GetJsonLdNodes(context.Page, out _);
        var entity = FindMainEntity(context, nodes);
        var name = entity is null ? null : JsonLd.GetString(entity, "headline") ?? JsonLd.GetString(entity, "name");

        if (string.IsNullOrWhiteSpace(name))
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var visible = string.Join(' ', context.Page.Headings.Select(heading => heading.Text).Append(context.Page.Title));

        return Done(ContainsPhrase(visible, name) || ContainsPhrase(name, context.Page.Headings.FirstOrDefault(heading => heading.Level == 1)?.Text)
            ? SeoCheckResult.Pass(S["The structured data names what the page shows."])
            : SeoCheckResult.Warn(
                S["The structured data names '{0}', which is not in the page's title or headings.", name],
                S["Structured data must describe the content people see on the page. Map the name or headline to the field the page shows as its title."],
                0.3)
                .WithEvidence([name]));
    }
}
