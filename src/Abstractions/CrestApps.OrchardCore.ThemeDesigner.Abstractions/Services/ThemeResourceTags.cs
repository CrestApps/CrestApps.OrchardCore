using System.Text.RegularExpressions;
using CrestApps.OrchardCore.SiteResources.Models;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Reads the stylesheet and script tags of a template, and finds the ones that ask for a name nothing defines. The
/// resource manager fails the whole page for such a name, so every way a template goes live is checked for it.
/// </summary>
public static partial class ThemeResourceTags
{
    /// <summary>
    /// Gets the stylesheet and script tags of a Liquid or Razor template, such as
    /// <c>{% style name: "theblogtheme" %}</c> or <c>&lt;script asp-name="theblogtheme"&gt;</c>. Tags without a name,
    /// or with a name worked out in code, are left out.
    /// </summary>
    /// <param name="template">The template's source.</param>
    public static IReadOnlyList<ThemeResourceTag> Get(string template)
    {
        if (string.IsNullOrEmpty(template))
        {
            return [];
        }

        return GetLiquid(template)
            .Concat(Named(RazorTagPattern().Matches(template)
                .Select(match => ReadTag(match, RazorArgumentPattern(), "asp-name", "asp-src", "version"))))
            .ToArray();
    }

    /// <summary>
    /// Gets the stylesheet and script tags of a Liquid template. A template kept in the site is Liquid, so only these
    /// load anything; a Razor tag in one is just text. Tags inside a comment or a raw block don't run and are left out.
    /// </summary>
    /// <param name="template">The template's Liquid.</param>
    public static IReadOnlyList<ThemeResourceTag> GetLiquid(string template)
        => string.IsNullOrEmpty(template)
            ? []
            : Named(LiquidTagPattern().Matches(LiquidInertBlockPattern().Replace(template, string.Empty))
                .Select(match => ReadTag(match, LiquidArgumentPattern(), "name", "src", "version")))
                .ToArray();

    /// <summary>
    /// Gets the Liquid tag of a template that loads <paramref name="resource"/>, as the template has it, or
    /// <see langword="null"/> when it has none.
    /// </summary>
    /// <param name="template">The template's source.</param>
    /// <param name="resource">The resource name.</param>
    public static string FindLiquidMarkup(string template, string resource)
        => LiquidTagPattern().Matches(template ?? string.Empty)
            .FirstOrDefault(match => string.Equals(ReadTag(match, LiquidArgumentPattern(), "name", "src", "version").Name, resource, StringComparison.OrdinalIgnoreCase))
            ?.Value;

    /// <summary>
    /// Gets the resources a Liquid template asks for by name that nothing defines.
    /// </summary>
    /// <param name="template">The template's Liquid.</param>
    /// <param name="isDefined">Whether a module, a theme or the site's resources define the tag's name.</param>
    public static IReadOnlyList<ThemeResourceTag> GetUndefined(string template, Func<ThemeResourceTag, bool> isDefined)
    {
        ArgumentNullException.ThrowIfNull(isDefined);

        var tags = GetLiquid(template);

        return tags
            .Where(tag => tag.Source is null)
            // A tag with its own file defines the name for the rest of the template.
            .Where(tag => !tags.Any(other => other.Source is not null && other.IsSameResource(tag)))
            .Where(tag => !isDefined(tag))
            .DistinctBy(tag => (tag.IsScript, tag.Name.ToLowerInvariant()))
            .ToArray();
    }

    /// <summary>
    /// Gets the resources the theme's own layout loads that <paramref name="layout"/> leaves out. A right-to-left
    /// variant, such as <c>bootstrap-rtl</c>, is not missed while the layout loads the resource it replaces.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout, in Liquid or Razor.</param>
    /// <param name="layout">The Liquid layout that replaces it.</param>
    public static IReadOnlyList<string> GetDropped(string themeLayout, string layout)
    {
        var kept = GetLiquid(layout).Select(tag => tag.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return Get(themeLayout)
            .Select(tag => tag.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => !kept.Contains(name))
            .Where(name => !name.EndsWith("-rtl", StringComparison.OrdinalIgnoreCase) || !kept.Contains(name[..^4]))
            .ToArray();
    }

    /// <summary>
    /// Gets what tells whether a tag's name is defined: by a module or theme, or by one of
    /// <paramref name="siteResources"/>. A site resource counts even when it is turned off or kept for another theme,
    /// because the page then gets an empty one by that name.
    /// </summary>
    /// <param name="resourceManager">The resource manager.</param>
    /// <param name="siteResources">The site resources to look the name up in.</param>
    public static Func<ThemeResourceTag, bool> CreateLookup(IResourceManager resourceManager, IEnumerable<SiteResource> siteResources)
    {
        ArgumentNullException.ThrowIfNull(resourceManager);
        ArgumentNullException.ThrowIfNull(siteResources);

        var names = siteResources
            .Where(resource => !string.IsNullOrEmpty(resource?.Name))
            .Select(resource => GetLookupKey(resource.Type == SiteResourceType.Script, resource.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Site resources have no version, so a tag asking for one can't mean them.
        return tag => (string.IsNullOrEmpty(tag.Version) && names.Contains(GetLookupKey(tag.IsScript, tag.Name))) ||
            resourceManager.FindResource(new RequireSettings
            {
                Type = tag.IsScript ? "script" : "stylesheet",
                Name = tag.Name,
                Version = tag.Version,
            }) is not null;
    }

    private static string GetLookupKey(bool isScript, string name)
        => (isScript ? "script:" : "stylesheet:") + name;

    private static IEnumerable<ThemeResourceTag> Named(IEnumerable<ThemeResourceTag> tags)
        => tags.Where(tag => !string.IsNullOrWhiteSpace(tag.Name) && !tag.Name.Contains('@'));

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

    [GeneratedRegex(@"\{%-?\s*(?<block>comment|raw)\s*-?%\}.*?\{%-?\s*end\k<block>\s*-?%\}", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex LiquidInertBlockPattern();

    [GeneratedRegex(@"\{%-?\s*(?<kind>style|script)\b(?<arguments>.*?)-?%\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex LiquidTagPattern();

    [GeneratedRegex(@"(?<key>[\w-]+)\s*:\s*(?:(?<quote>[""'])(?<value>.*?)\k<quote>|(?<variable>[\w.]+))", RegexOptions.CultureInvariant)]
    private static partial Regex LiquidArgumentPattern();

    [GeneratedRegex(@"<(?<kind>style|script)\b(?<arguments>(?:[^>""']|""[^""]*""|'[^']*')*)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RazorTagPattern();

    [GeneratedRegex(@"(?<key>[\w-]+)\s*=\s*(?<quote>[""'])(?<value>.*?)\k<quote>", RegexOptions.CultureInvariant)]
    private static partial Regex RazorArgumentPattern();
}
