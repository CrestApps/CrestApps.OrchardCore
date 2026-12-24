using CrestApps.OrchardCore.Theming.Models;

namespace CrestApps.OrchardCore.Theming.Services;

/// <summary>
/// Resolves the logo and the name a theme shows in its header.
/// </summary>
public interface IThemeBrandingService
{
    /// <summary>
    /// Gets what the header shows.
    /// </summary>
    /// <returns>The site's branding.</returns>
    Task<ThemeBranding> GetAsync();
}
