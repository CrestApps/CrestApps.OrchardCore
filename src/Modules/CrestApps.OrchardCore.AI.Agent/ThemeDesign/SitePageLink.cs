namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// An address on this site that a page links to or shows.
/// </summary>
/// <param name="Address">The address as a browser requests it.</param>
/// <param name="Path">The path without the site's own prefix.</param>
/// <param name="IsImage">Whether the page shows it as an image.</param>
internal sealed record SitePageLink(string Address, string Path, bool IsImage);
