using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Seo.Audits.Checks;

/// <summary>
/// The base of the built-in checks: their localizer and the helpers they share.
/// </summary>
internal abstract partial class SeoCheckBase : ISeoCheck
{
    /// <summary>
    /// The schema.org types of articles, whose pages need an author and a date.
    /// </summary>
    protected static readonly HashSet<string> ArticleTypes = new(StringComparer.Ordinal)
    {
        "Article",
        "BlogPosting",
        "NewsArticle",
        "TechArticle",
        "Report",
        "ScholarlyArticle",
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoCheckBase"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer of the checks.</param>
    protected SeoCheckBase(IStringLocalizer<SeoCheckBase> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public abstract string Id { get; }

    /// <inheritdoc/>
    public abstract SeoCheckCategory Category { get; }

    /// <inheritdoc/>
    public abstract SeoLens Lenses { get; }

    /// <inheritdoc/>
    public abstract SeoCheckSeverity Severity { get; }

    /// <inheritdoc/>
    public abstract string Source { get; }

    /// <inheritdoc/>
    public virtual string SourceUrl => null;

    /// <inheritdoc/>
    public abstract LocalizedString Title { get; }

    /// <inheritdoc/>
    public ValueTask<SeoCheckResult> EvaluateAsync(SeoAuditContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return EvaluateCoreAsync(context);
    }

    /// <summary>
    /// Evaluates the check.
    /// </summary>
    /// <param name="context">The page.</param>
    /// <returns>The result.</returns>
    protected abstract ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context);

    /// <summary>
    /// Wraps a result in a completed task.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The task.</returns>
    protected static ValueTask<SeoCheckResult> Done(SeoCheckResult result)
        => ValueTask.FromResult(result);

    /// <summary>
    /// Folds a text for comparison: lower case, without accents, with single spaces between words.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The folded text.</returns>
    internal static string Fold(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);

            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return SpacesPattern().Replace(builder.ToString(), " ").Trim();
    }

    /// <summary>
    /// Decides whether a text holds a phrase, ignoring case, accents and punctuation.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="phrase">The phrase.</param>
    /// <returns><see langword="true"/> when the text holds the phrase as whole words.</returns>
    internal static bool ContainsPhrase(string text, string phrase)
    {
        var folded = Fold(phrase);

        return folded.Length > 0 && $" {Fold(text)} ".Contains($" {folded} ", StringComparison.Ordinal);
    }

    /// <summary>
    /// Counts how often a phrase is used in a text, as whole words.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="phrase">The phrase.</param>
    /// <returns>The number of uses.</returns>
    internal static int CountPhrase(string text, string phrase)
    {
        var folded = Fold(phrase);

        if (folded.Length == 0)
        {
            return 0;
        }

        var haystack = $" {Fold(text)} ";
        var needle = $" {folded} ";
        var count = 0;
        var index = 0;

        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length - 1;
        }

        return count;
    }

    /// <summary>
    /// Decides whether a heading asks a question.
    /// </summary>
    /// <param name="text">The heading.</param>
    /// <returns><see langword="true"/> when it ends with a question mark or starts with a question word.</returns>
    internal static bool IsQuestion(string text)
        => !string.IsNullOrWhiteSpace(text) &&
            (text.TrimEnd().EndsWith('?') || QuestionStartPattern().IsMatch(text.TrimStart()));

    /// <summary>
    /// Parses the page's JSON-LD into its nodes.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="valid">Whether every script parsed.</param>
    /// <returns>The nodes.</returns>
    internal static List<JsonObject> GetJsonLdNodes(SeoPage page, out bool valid)
    {
        var nodes = new List<JsonObject>();

        valid = true;

        foreach (var script in page.JsonLd)
        {
            if (JsonLd.TryParseNodes(script, out var parsed))
            {
                nodes.AddRange(parsed);
            }
            else
            {
                valid = false;
            }
        }

        return nodes;
    }

    /// <summary>
    /// Finds the node that describes the page's main entity: the one of the audit's schema type, or the first node
    /// that is not the site, its publisher or a breadcrumb trail.
    /// </summary>
    /// <param name="context">The page.</param>
    /// <param name="nodes">The JSON-LD nodes.</param>
    /// <returns>The node, or <see langword="null"/>.</returns>
    internal static JsonObject FindMainEntity(SeoAuditContext context, IEnumerable<JsonObject> nodes)
        => nodes.FirstOrDefault(node => context.SchemaType is not null && JsonLd.GetType(node) == context.SchemaType)
            ?? nodes.FirstOrDefault(node => JsonLd.GetType(node) is { } type && !_siteTypes.Contains(type));

    /// <summary>
    /// Gets the words of the blocks under each heading: the text before the first heading, then each section.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>The heading index (-1 before the first heading) and the words of its section.</returns>
    internal static IEnumerable<(int HeadingIndex, int Words)> GetSections(SeoPage page)
        => page.Blocks
            .GroupBy(block => block.HeadingIndex)
            .Select(group => (group.Key, group.Sum(block => TextStatistics.CountWords(block.Text))));

    private static readonly HashSet<string> _siteTypes = new(StringComparer.Ordinal)
    {
        "WebSite",
        "Organization",
        "Person",
        "BreadcrumbList",
        "SearchAction",
        "ImageObject",
    };

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SpacesPattern();

    [GeneratedRegex(@"^(how|what|why|when|where|which|who|whom|whose|can|could|should|would|will|do|does|did|is|are|was|were|has|have|may|must)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex QuestionStartPattern();
}
