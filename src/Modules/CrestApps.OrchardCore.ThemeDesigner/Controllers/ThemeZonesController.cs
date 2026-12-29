using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using LayersPermissions = OrchardCore.Layers.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// The site's list of zones, for sites without Orchard Core's own page of it. Both change the same setting.
/// </summary>
[Feature(ThemeDesignerConstants.Features.Layers)]
[Admin("appearance-customizations/zones", "ThemeZones")]
public sealed class ThemeZonesController : Controller
{
    private static readonly char[] _separators = [' ', ',', '\r', '\n'];

    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public ThemeZonesController(
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        INotifier notifier,
        IHtmlLocalizer<ThemeZonesController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    public async Task<IActionResult> Index(string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LayersPermissions.ManageLayers))
        {
            return Forbid();
        }

        return await ShowAsync(string.Join(", ", await Zones.GetSiteListAsync()), returnUrl);
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    public async Task<IActionResult> IndexPost(ThemeZonesViewModel model, [FromQuery] string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LayersPermissions.ManageLayers))
        {
            return Forbid();
        }

        var errors = await Zones.SaveSiteListAsync(Split(model.Zones));

        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                ModelState.AddModelError(nameof(model.Zones), error);
            }

            return await ShowAsync(model.Zones, returnUrl);
        }

        await _notifier.SuccessAsync(H["The zones are saved."]);

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }

    // The type is internal, which the constructor of a public controller can't take.
    private ThemeZones Zones
        => _serviceProvider.GetRequiredService<ThemeZones>();

    private static string[] Split(string zones)
        => (zones ?? string.Empty).Split(_separators, StringSplitOptions.RemoveEmptyEntries);

    private async Task<IActionResult> ShowAsync(string zones, string returnUrl)
        => View(nameof(Index), new ThemeZonesViewModel
        {
            Zones = zones,
            LayoutZones = (await Zones.FindInLayoutAsync(ThemeProfileContent.Empty)).Except(Split(zones), StringComparer.OrdinalIgnoreCase).ToArray(),
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null,
        });
}
