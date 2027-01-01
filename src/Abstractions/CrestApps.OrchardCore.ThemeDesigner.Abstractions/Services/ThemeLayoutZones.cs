using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Tells which zones a layout shows.
/// </summary>
public static partial class ThemeLayoutZones
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>
    /// Gets whether the source of a layout names a zone, in Liquid or Razor. One that doesn't never shows what is in it.
    /// </summary>
    /// <param name="layout">The source of the layout.</param>
    /// <param name="zone">The zone.</param>
    public static bool IsNamedIn(string layout, string zone)
        => !string.IsNullOrEmpty(layout) &&
            !string.IsNullOrEmpty(zone) &&
            (Regex.IsMatch(layout, $@"\b(?:Model|ThemeLayout)\.{Regex.Escape(zone)}\b", Options) ||
                // Not a text that is translated, nor the value of an attribute such as class or id.
                Regex.IsMatch(layout, $@"(?<!\b[TS]\[\s*)(?<!(?<!\bname)(?<=[\w-])=)([""']){Regex.Escape(zone)}\1(?!\s*\|\s*t\b)", Options));

    /// <summary>
    /// Gets whether the source of a layout shows all it renders itself. One that leaves a part of the page to another file may
    /// show a zone there.
    /// </summary>
    /// <param name="layout">The source of the layout.</param>
    public static bool IsComplete(string layout)
        => !string.IsNullOrEmpty(layout) && !PartialPattern().IsMatch(layout);

    [GeneratedRegex(@"<partial\s|Partial(?:Async)?\(|\{%-?\s*(?:include|render)\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartialPattern();
}
