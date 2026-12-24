using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Extensions;
using OrchardCore.Themes.Models;

namespace CrestApps.OrchardCore.Theming.Drivers;

/// <summary>
/// Adds links to the color schemes and to the logo settings on Design › Themes, on the card of every theme that builds
/// on this module.
/// </summary>
internal sealed class ThemeEntryThemingDisplayDriver : DisplayDriver<ThemeEntry>
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IExtensionManager _extensionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeEntryThemingDisplayDriver"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="extensionManager">The extension manager, which knows what each theme depends on.</param>
    public ThemeEntryThemingDisplayDriver(
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IExtensionManager extensionManager)
    {
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _extensionManager = extensionManager;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(ThemeEntry model, BuildDisplayContext context)
    {
        // The dependencies of a theme include those of its base themes, at any depth.
        if (model.Extension is null ||
            !_extensionManager.GetFeatureDependencies(model.Extension.Id).Any(feature => feature.Id == ThemingConstants.Features.Area))
        {
            return null;
        }

        return View("ThemeEntryTheming", model)
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ThemingPermissions.ManageSiteTheme))
            .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "FooterEnd:4");
    }
}
