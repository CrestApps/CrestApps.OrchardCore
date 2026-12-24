using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.Services;
using OrchardCore.Entities;
using OrchardCore.Media;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Theming.Core.Services;

/// <summary>
/// Resolves the header's logo and name from the site settings.
/// </summary>
public sealed class ThemeBrandingService : IThemeBrandingService
{
    private readonly ISiteService _siteService;
    private readonly IMediaFileStore _mediaFileStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeBrandingService"/> class.
    /// </summary>
    /// <param name="siteService">The site settings.</param>
    /// <param name="mediaFileStore">The media library the logo is kept in.</param>
    public ThemeBrandingService(
        ISiteService siteService,
        IMediaFileStore mediaFileStore)
    {
        _siteService = siteService;
        _mediaFileStore = mediaFileStore;
    }

    /// <inheritdoc/>
    public async Task<ThemeBranding> GetAsync()
    {
        var site = await _siteService.GetSiteSettingsAsync();
        var settings = site.TryGet<ThemeBrandingSettings>(out var stored) ? stored : new ThemeBrandingSettings();
        var lightLogoUrl = GetLogoUrl(settings, settings.LogoPath);
        var darkLogoUrl = GetLogoUrl(settings, settings.DarkLogoPath);
        var logoUrl = lightLogoUrl ?? darkLogoUrl;

        // A header with neither a logo nor a name would have no way home.
        return new ThemeBranding(site.SiteName, logoUrl, darkLogoUrl == logoUrl ? null : darkLogoUrl, settings.ShowSiteName || logoUrl is null);
    }

    private string GetLogoUrl(ThemeBrandingSettings settings, string path)
        => settings.ShowLogo && !string.IsNullOrWhiteSpace(path) ? _mediaFileStore.MapPathToPublicUrl(path) : null;
}
