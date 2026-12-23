using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Theming.ViewModels;

/// <summary>
/// The logo and site name settings.
/// </summary>
public class ThemeBrandingSettingsViewModel
{
    /// <summary>
    /// Gets or sets whether the site's name is shown.
    /// </summary>
    public bool ShowSiteName { get; set; }

    /// <summary>
    /// Gets or sets whether the logo is shown.
    /// </summary>
    public bool ShowLogo { get; set; }

    /// <summary>
    /// Gets or sets the logo to upload.
    /// </summary>
    public IFormFile LogoFile { get; set; }

    /// <summary>
    /// Gets or sets whether the current logo is removed.
    /// </summary>
    public bool RemoveLogo { get; set; }

    /// <summary>
    /// Gets or sets the address of the current logo.
    /// </summary>
    [BindNever]
    public string LogoUrl { get; set; }

    /// <summary>
    /// Gets or sets the logo for dark mode to upload.
    /// </summary>
    public IFormFile DarkLogoFile { get; set; }

    /// <summary>
    /// Gets or sets whether the current logo for dark mode is removed.
    /// </summary>
    public bool RemoveDarkLogo { get; set; }

    /// <summary>
    /// Gets or sets the address of the current logo for dark mode.
    /// </summary>
    [BindNever]
    public string DarkLogoUrl { get; set; }

    /// <summary>
    /// Gets or sets the site's name, shown beside the setting.
    /// </summary>
    [BindNever]
    public string SiteName { get; set; }

    /// <summary>
    /// Gets or sets the file extensions of the accepted images, for the file picker.
    /// </summary>
    [BindNever]
    public string AcceptedExtensions { get; set; }
}
