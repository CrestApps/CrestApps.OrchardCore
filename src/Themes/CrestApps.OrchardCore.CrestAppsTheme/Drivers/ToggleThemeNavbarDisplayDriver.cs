using CrestApps.OrchardCore.Theming;
using OrchardCore;
using OrchardCore.Admin.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Extensions;
using OrchardCore.Themes.Services;

namespace CrestApps.OrchardCore.CrestAppsTheme.Drivers;

/// <summary>
/// Adds the light, dark and color scheme menu to the site's header while the site uses this theme or one built on it.
/// TheTheme adds its own only when it is the site's theme itself.
/// </summary>
internal sealed class ToggleThemeNavbarDisplayDriver : DisplayDriver<Navbar>
{
    private readonly ISiteThemeService _siteThemeService;
    private readonly IExtensionManager _extensionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ToggleThemeNavbarDisplayDriver"/> class.
    /// </summary>
    /// <param name="siteThemeService">The service that knows the site's theme.</param>
    /// <param name="extensionManager">The extension manager, which knows what the site's theme is built on.</param>
    public ToggleThemeNavbarDisplayDriver(
        ISiteThemeService siteThemeService,
        IExtensionManager extensionManager)
    {
        _siteThemeService = siteThemeService;
        _extensionManager = extensionManager;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(Navbar model, BuildDisplayContext context)
        => View("ToggleTheme", model)
            .RenderWhen(IsSiteThemeAsync)
            .Location(OrchardCoreConstants.DisplayType.Detail, "Content:10");

    private async Task<bool> IsSiteThemeAsync()
    {
        var name = await _siteThemeService.GetSiteThemeNameAsync();

        return !string.IsNullOrEmpty(name) &&
            (name == ThemingConstants.CrestAppsThemeId ||
            _extensionManager.GetFeatureDependencies(name).Any(feature => feature.Id == ThemingConstants.CrestAppsThemeId));
    }
}
