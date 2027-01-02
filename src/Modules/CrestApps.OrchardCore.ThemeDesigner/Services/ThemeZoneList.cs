namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The zones the widgets of a profile can go in.
/// </summary>
/// <param name="Names">Every zone: those of the site's list first, then those of the layout, then those only a widget
/// names.</param>
/// <param name="NotShown">The zones the layout of the profile doesn't show, whoever names them, or none when it can't be read
/// and may show them.</param>
internal sealed record ThemeZoneList(IReadOnlyList<string> Names, IReadOnlyList<string> NotShown)
{
    /// <summary>
    /// Gets the zones the layout shows, as far as is known.
    /// </summary>
    public IReadOnlyList<string> Shown => Names.Where(IsShown).ToArray();

    /// <summary>
    /// Gets whether the layout shows the zone, as far as is known.
    /// </summary>
    /// <param name="zone">The zone.</param>
    public bool IsShown(string zone)
        => !NotShown.Contains(zone, StringComparer.OrdinalIgnoreCase);
}
