using System.Text.RegularExpressions;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Knows the parts of a starter design in its templates and stylesheets: the class names that start with <c>sd-</c>.
/// </summary>
public static partial class ThemeStarterDesignParts
{
    /// <summary>
    /// Gets whether a text has a part of a starter design.
    /// </summary>
    /// <param name="content">The Liquid or CSS.</param>
    public static bool HasAny(string content)
        => content is not null && PartPattern().IsMatch(content);

    /// <summary>
    /// Gets whether a text is still the design's, with changes, and not something else in its place: it has at least half of
    /// the parts.
    /// </summary>
    /// <param name="before">The Liquid or CSS of the design.</param>
    /// <param name="after">The Liquid or CSS that takes its place.</param>
    public static bool AreKept(string before, string after)
    {
        var parts = Read(before);

        return parts.Count == 0 || parts.Count(Read(after).Contains) * 2 >= parts.Count;
    }

    /// <summary>
    /// Gets whether a stylesheet does for the pages what the one of the design does: visitors get it on every page, and it has
    /// the rules of the design.
    /// </summary>
    /// <param name="made">The stylesheet as the design makes it.</param>
    /// <param name="existing">The one that is there.</param>
    public static bool IsStylesheetKept(ThemeProfileItem made, ThemeProfileItem existing)
    {
        ArgumentNullException.ThrowIfNull(made);
        ArgumentNullException.ThrowIfNull(existing);

        return !existing.Hidden &&
            existing.Resource is { Enabled: true, Type: SiteResourceType.Stylesheet } resource &&
            resource.Placement == made.Resource.Placement &&
            resource.Target == made.Resource.Target &&
            AreKept(made.Resource.Content, resource.Content);
    }

    private static HashSet<string> Read(string content)
        => PartPattern().Matches(content ?? string.Empty).Select(match => match.Value).ToHashSet(StringComparer.Ordinal);

    // Not the variables, such as --sd-accent: a stylesheet that only sets those has no part.
    [GeneratedRegex(@"(?<![\w-])sd-[\w-]+")]
    private static partial Regex PartPattern();
}
