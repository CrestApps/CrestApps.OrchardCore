using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Spots, in a template the AI saved, the mistakes that make a theme look broken although the template is valid:
/// a layout that no longer loads the theme's own stylesheets and scripts, and styling written inline instead of in
/// the stylesheet.
/// </summary>
internal static partial class ThemeTemplateReview
{
    /// <summary>
    /// The number of inline style attributes above which a template is told to move them into the stylesheet.
    /// </summary>
    public const int MaxInlineStyles = 3;

    /// <summary>
    /// Gets whether a template renders the page layout: <c>Layout</c> or one of its alternates.
    /// </summary>
    /// <param name="name">The template name.</param>
    public static bool IsLayout(string name)
        => string.Equals(name, "Layout", StringComparison.OrdinalIgnoreCase) ||
            (name?.StartsWith("Layout_", StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>
    /// Gets the stylesheet and script tags of a Liquid or Razor template, such as
    /// <c>{% style name: "theblogtheme" %}</c> or <c>&lt;script asp-name="theblogtheme"&gt;</c>. Tags without a name,
    /// or with a name worked out in code, are left out.
    /// </summary>
    /// <param name="template">The template's source.</param>
    public static IReadOnlyList<ThemeResourceTag> GetResourceTags(string template)
    {
        if (string.IsNullOrEmpty(template))
        {
            return [];
        }

        return GetLiquidResourceTags(template)
            .Concat(Named(RazorTagPattern().Matches(template)
                .Select(match => ReadTag(match, RazorArgumentPattern(), "asp-name", "asp-src", "version"))))
            .ToArray();
    }

    // The templates saved here are Liquid, so only their Liquid tags load anything; a Razor tag in one is just text.
    private static ThemeResourceTag[] GetLiquidResourceTags(string template)
        => Named(LiquidTagPattern().Matches(template ?? string.Empty)
            .Select(match => ReadTag(match, LiquidArgumentPattern(), "name", "src", "version")))
            .ToArray();

    private static IEnumerable<ThemeResourceTag> Named(IEnumerable<ThemeResourceTag> tags)
        => tags.Where(tag => !string.IsNullOrWhiteSpace(tag.Name) && !tag.Name.Contains('@'));

    /// <summary>
    /// Gets the names of the resources a Liquid or Razor template asks the resource manager for.
    /// </summary>
    /// <param name="template">The template's source.</param>
    public static IReadOnlyList<string> GetResourceNames(string template)
        => GetResourceTags(template)
            .Select(tag => tag.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>
    /// Gets the resources the theme's own layout loads that <paramref name="layout"/> leaves out. A right-to-left
    /// variant, such as <c>bootstrap-rtl</c>, is not missed while the layout loads the resource it replaces.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout.</param>
    /// <param name="layout">The layout the AI saved.</param>
    public static IReadOnlyList<string> GetDroppedResources(string themeLayout, string layout)
    {
        var kept = GetLiquidResourceTags(layout).Select(tag => tag.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return GetResourceNames(themeLayout)
            .Where(name => !kept.Contains(name))
            .Where(name => !name.EndsWith("-rtl", StringComparison.OrdinalIgnoreCase) || !kept.Contains(name[..^4]))
            .ToArray();
    }

    /// <summary>
    /// Gets the resources <paramref name="template"/> asks for by name that nothing defines. The resource manager fails
    /// the whole page for such a name, so the template must not be saved.
    /// </summary>
    /// <param name="template">The template's Liquid source.</param>
    /// <param name="isDefined">Whether a module, a theme or the site's resources define the tag's name.</param>
    public static IReadOnlyList<ThemeResourceTag> GetUndefinedResources(string template, Func<ThemeResourceTag, bool> isDefined)
    {
        var tags = GetLiquidResourceTags(template);

        return tags
            .Where(tag => tag.Source is null)
            // A tag with its own file defines the name for the rest of the template.
            .Where(tag => !tags.Any(other => other.Source is not null && other.IsSameResource(tag)))
            .Where(tag => !isDefined(tag))
            .DistinctBy(tag => (tag.IsScript, tag.Name.ToLowerInvariant()))
            .ToArray();
    }

    /// <summary>
    /// Gets which of <paramref name="resources"/> the theme's own layout creates in code, such as a stylesheet whose
    /// address depends on the site's settings. A Liquid layout can't load them, so it can't stand in for that layout.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout.</param>
    /// <param name="resources">The names of resources of the theme's layout.</param>
    /// <param name="isDefined">Whether a module, a theme or the site's resources define the tag's name.</param>
    public static IReadOnlyList<string> GetResourcesMadeInCode(string themeLayout, IEnumerable<string> resources, Func<ThemeResourceTag, bool> isDefined)
    {
        var tags = GetResourceTags(themeLayout);

        return resources
            .Where(name => !tags
                .Where(tag => string.Equals(tag.Name, name, StringComparison.OrdinalIgnoreCase))
                .Any(tag => tag.HasStaticSource || isDefined(tag)))
            .ToArray();
    }

    /// <summary>
    /// Gets the Liquid tag that loads <paramref name="resource"/> the way the theme's own layout does: its own tag when
    /// that layout is Liquid, or the Liquid equivalent of a Razor tag.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout.</param>
    /// <param name="resource">The resource name.</param>
    public static string GetLiquidTag(string themeLayout, string resource)
    {
        foreach (Match match in LiquidTagPattern().Matches(themeLayout ?? string.Empty))
        {
            var tagName = ReadTag(match, LiquidArgumentPattern(), "name", "src", "version").Name;

            if (string.Equals(tagName, resource, StringComparison.OrdinalIgnoreCase))
            {
                return match.Value;
            }
        }

        var tag = GetResourceTags(themeLayout)
            .FirstOrDefault(tag => string.Equals(tag.Name, resource, StringComparison.OrdinalIgnoreCase));

        if (tag is null)
        {
            return $"{{% style name: \"{resource}\" %}}";
        }

        // A theme layout that names its own file defines the resource there, so the Liquid tag must name it too.
        var source = tag.HasStaticSource ? $", src: \"{tag.Source}\"" : string.Empty;

        return tag.IsScript
            ? $"{{% script name: \"{resource}\"{source}, at: \"Foot\" %}}"
            : $"{{% style name: \"{resource}\"{source} %}}";
    }

    /// <summary>
    /// The size under which the site's own stylesheets can't carry a new theme, in bytes.
    /// </summary>
    public const int MinNewThemeStylesheetBytes = 3000;

    /// <summary>
    /// Gets whether a draft layout builds a new theme: it leaves out stylesheets or scripts the theme's own layout
    /// loads.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout.</param>
    /// <param name="draftLayout">The draft's layout.</param>
    public static bool IsNewTheme(string themeLayout, string draftLayout)
        => !string.IsNullOrEmpty(draftLayout) && GetDroppedResources(themeLayout, draftLayout).Count > 0;

    /// <summary>
    /// Builds the to-do list a preview of a new theme returns: the parts of the page the theme still draws and a
    /// stylesheet too small to style the page.
    /// </summary>
    /// <param name="rendered">The templates that drew the page.</param>
    /// <param name="siteStylesheetBytes">The size of the site's own stylesheets on the page.</param>
    public static IReadOnlyList<string> GetNewThemeAdvice(IEnumerable<(string Name, string Source)> rendered, long siteStylesheetBytes)
    {
        var advice = new List<string>();

        var themeDrawn = rendered
            .Where(template => template.Source is not ("theme draft" or "published template"))
            .Where(template => !IsLayout(template.Name))
            .Select(template => $"{template.Name} ({template.Source})")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (themeDrawn.Length > 0)
        {
            advice.Add("These parts of the page are still drawn by the theme's own templates, with its markup and class names: " +
                string.Join(", ", themeDrawn) +
                ". Replace the ones that show content or the old look (banners, lists, item pages) under exactly these names, with your own markup and classes.");
        }

        if (siteStylesheetBytes < MinNewThemeStylesheetBytes)
        {
            advice.Add($"The site's own stylesheets on this page add up to {siteStylesheetBytes:N0} bytes, too little to style a new theme, so most of the page keeps Bootstrap's defaults. Write the complete stylesheet: base text and colors, header and menu (also collapsed on phones), the hero, the cards, the item page, buttons, forms, the pager, the footer and @media rules for phones.");
        }

        return advice;
    }

    /// <summary>
    /// Counts the inline <c>style</c> attributes in a template.
    /// </summary>
    /// <param name="template">The template's source.</param>
    public static int CountInlineStyles(string template)
        => string.IsNullOrEmpty(template) ? 0 : InlineStylePattern().Count(template);

    private static ThemeResourceTag ReadTag(Match tag, Regex argumentPattern, string nameKey, string sourceKey, string versionKey)
    {
        var arguments = argumentPattern.Matches(tag.Groups["arguments"].Value)
            .DistinctBy(match => match.Groups["key"].Value.ToLowerInvariant())
            .ToDictionary(
                match => match.Groups["key"].Value,
                // A Liquid variable is worked out in code, like a Razor expression.
                match => match.Groups["variable"].Success ? "@" + match.Groups["variable"].Value : match.Groups["value"].Value,
                StringComparer.OrdinalIgnoreCase);

        return new ThemeResourceTag(
            arguments.GetValueOrDefault(nameKey),
            string.Equals(tag.Groups["kind"].Value, "script", StringComparison.OrdinalIgnoreCase),
            arguments.GetValueOrDefault(sourceKey),
            arguments.GetValueOrDefault(versionKey));
    }

    [GeneratedRegex(@"\{%-?\s*(?<kind>style|script)\b(?<arguments>.*?)-?%\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex LiquidTagPattern();

    [GeneratedRegex(@"(?<key>[\w-]+)\s*:\s*(?:(?<quote>[""'])(?<value>.*?)\k<quote>|(?<variable>[\w.]+))", RegexOptions.CultureInvariant)]
    private static partial Regex LiquidArgumentPattern();

    [GeneratedRegex(@"<(?<kind>style|script)\b(?<arguments>(?:[^>""']|""[^""]*""|'[^']*')*)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RazorTagPattern();

    [GeneratedRegex(@"(?<key>[\w-]+)\s*=\s*(?<quote>[""'])(?<value>.*?)\k<quote>", RegexOptions.CultureInvariant)]
    private static partial Regex RazorArgumentPattern();

    [GeneratedRegex(@"\sstyle\s*=\s*[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InlineStylePattern();
}

/// <summary>
/// A stylesheet or script tag of a template.
/// </summary>
/// <param name="Name">The resource's name.</param>
/// <param name="IsScript">Whether it is a script tag.</param>
/// <param name="Source">The file the tag names, or <see langword="null"/> when it asks for the resource by name only.</param>
/// <param name="Version">The version the tag asks for.</param>
internal sealed record ThemeResourceTag(string Name, bool IsScript, string Source, string Version)
{
    /// <summary>
    /// Gets whether the tag names a file that a Liquid template can name too, rather than one worked out in code.
    /// </summary>
    public bool HasStaticSource => !string.IsNullOrEmpty(Source) && !Source.Contains('@');

    /// <summary>
    /// Gets whether <paramref name="other"/> is about the same stylesheet or script.
    /// </summary>
    /// <param name="other">The other tag.</param>
    public bool IsSameResource(ThemeResourceTag other)
        => IsScript == other.IsScript && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);
}
