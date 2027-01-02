using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// What the starter designs do with the site's Footer zone: they have a footer of their own, and a setting that shows the
/// widgets in the zone too.
/// </summary>
internal static class StarterDesignFooter
{
    /// <summary>
    /// The zone.
    /// </summary>
    public const string Zone = "Footer";

    /// <summary>
    /// The name of the parameter that shows the widgets in the zone.
    /// </summary>
    public const string WidgetsParameter = "footerWidgets";

    /// <summary>
    /// Gets whether the design of a profile doesn't show the widgets in the zone, and could.
    /// </summary>
    /// <param name="applied">The design the profile was made from, if any.</param>
    public static bool LeavesOutWidgets(ThemeProfileStarterDesign applied)
        => LeavesOutWidgets(applied?.Settings);

    /// <summary>
    /// Gets whether a design with these values doesn't show the widgets in the zone, and could.
    /// </summary>
    /// <param name="settings">The values, if any.</param>
    public static bool LeavesOutWidgets(ThemeStarterDesignSettings settings)
        => settings?.Values.GetValueOrDefault(WidgetsParameter) == "false";
}
