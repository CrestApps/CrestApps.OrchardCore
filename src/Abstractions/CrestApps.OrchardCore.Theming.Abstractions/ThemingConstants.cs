namespace CrestApps.OrchardCore.Theming;

/// <summary>
/// The constants of the theming building block.
/// </summary>
public static class ThemingConstants
{
    /// <summary>
    /// The name of the color scheme a new site's default is.
    /// </summary>
    public const string ShippedDefaultScheme = "Gray";

    /// <summary>
    /// The id of the CrestApps front-end theme, the default theme of the front-end views in this solution.
    /// </summary>
    public const string CrestAppsThemeId = "CrestApps.OrchardCore.CrestAppsTheme";

    /// <summary>
    /// The attribute of the page's <c>html</c> element that names its color scheme. The stylesheet of the schemes
    /// selects on it, and the scheme picker changes it.
    /// </summary>
    public const string SchemeAttribute = "data-cs-scheme";

    /// <summary>
    /// The group of the site theme's page in the site settings, which holds the logo and the site name. A module or a theme
    /// adds its own settings to the page with a display driver for this group.
    /// </summary>
    public const string SettingsGroupId = "site-theme";

    /// <summary>
    /// The feature ids of the theming module.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The color schemes, the scheme picker and the logo settings of front-end themes.
        /// </summary>
        public const string Area = "CrestApps.OrchardCore.Theming";
    }
}
