namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The zones the widgets of a profile can go in.
/// </summary>
/// <param name="Names">Every zone: those of the site's list first, then those of the layout, then those only a widget
/// names.</param>
/// <param name="Unknown">The zones only a widget names, or none when the layout can't be read and may have them.</param>
internal sealed record ThemeZoneList(IReadOnlyList<string> Names, IReadOnlyList<string> Unknown)
{
    /// <summary>
    /// Gets whether nothing but a widget names the zone.
    /// </summary>
    /// <param name="zone">The zone.</param>
    public bool IsUnknown(string zone)
        => Unknown.Contains(zone, StringComparer.OrdinalIgnoreCase);
}
