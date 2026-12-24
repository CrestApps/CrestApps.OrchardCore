namespace CrestApps.OrchardCore.Theming.Models;

/// <summary>
/// The site settings of what a front-end theme shows in its header: the site's logo, its name, or both.
/// </summary>
public sealed class ThemeBrandingSettings
{
    /// <summary>
    /// Gets or sets whether the site's name is shown. A header with no logo to show shows the name anyway.
    /// </summary>
    public bool ShowSiteName { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the logo is shown, once one is uploaded.
    /// </summary>
    public bool ShowLogo { get; set; } = true;

    /// <summary>
    /// Gets or sets the path of the logo in the media library, such as <c>site-theme/logo.png</c>.
    /// </summary>
    public string LogoPath { get; set; }

    /// <summary>
    /// Gets or sets the path of the logo for dark mode in the media library. When only one of the two logos is set, it is
    /// shown in both modes.
    /// </summary>
    public string DarkLogoPath { get; set; }
}
