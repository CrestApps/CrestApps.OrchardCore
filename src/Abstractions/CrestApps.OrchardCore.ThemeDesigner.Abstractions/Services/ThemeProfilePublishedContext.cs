namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A change of what the site shows.
/// </summary>
/// <param name="Before">What the site showed, empty when no profile was published.</param>
/// <param name="After">What the site shows now, empty when no profile is published.</param>
public sealed record ThemeProfilePublishedContext(ThemeProfileContent Before, ThemeProfileContent After);
