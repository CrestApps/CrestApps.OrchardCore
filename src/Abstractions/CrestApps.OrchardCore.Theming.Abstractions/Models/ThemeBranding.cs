namespace CrestApps.OrchardCore.Theming.Models;

/// <summary>
/// What a theme shows in its header, resolved from <see cref="ThemeBrandingSettings"/>.
/// </summary>
/// <param name="SiteName">The site's name. A logo shown alone uses it as its alternative text.</param>
/// <param name="LogoUrl">The address of the logo, or <see langword="null"/> when no logo is shown.</param>
/// <param name="DarkLogoUrl">
/// The address of the logo for dark mode, or <see langword="null"/> when <paramref name="LogoUrl"/> is shown in both modes.
/// </param>
/// <param name="ShowSiteName">Whether the name is shown. It always is when there is no logo.</param>
public sealed record ThemeBranding(string SiteName, string LogoUrl, string DarkLogoUrl, bool ShowSiteName);
