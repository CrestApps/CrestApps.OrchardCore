using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Theming;

/// <summary>
/// The permissions of the theming building block.
/// </summary>
public static class ThemingPermissions
{
    /// <summary>
    /// Lets a user change how the site's theme looks: its color schemes, its logo and whether its name is shown.
    /// </summary>
    public static readonly Permission ManageSiteTheme = new(
        "ManageSiteTheme",
        LocalizationSource.Create("Manage the site's color schemes and logo", typeof(ThemingPermissions)));
}
