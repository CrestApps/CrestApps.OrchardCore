using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using LayersPermissions = OrchardCore.Layers.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// Design › Layers: the site's layers, which say when the widgets in them show. They are Orchard Core's own, so the widgets of
/// every profile and those of the site share them, and a change applies at once.
/// </summary>
[Feature(ThemeDesignerFeatures.Layers)]
[Admin]
public sealed class ThemeLayersController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IThemeLayers _layers;
    private readonly ThemeSiteWidgetsOptions _siteWidgetsOptions;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public ThemeLayersController(
        IAuthorizationService authorizationService,
        IThemeLayers layers,
        IOptions<ThemeSiteWidgetsOptions> siteWidgetsOptions,
        INotifier notifier,
        IHtmlLocalizer<ThemeLayersController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _layers = layers;
        _siteWidgetsOptions = siteWidgetsOptions.Value;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    [Admin("design/layers", "ThemeLayersIndex")]
    public async Task<IActionResult> Index(
        string search,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        search = search?.Trim();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var layers = await _layers.ListPageAsync(search, pager.GetStartIndex(), pager.PageSize);
        var routeData = new RouteData();

        if (!string.IsNullOrEmpty(search))
        {
            routeData.Values.TryAdd(nameof(search), search);
        }

        return View(new ThemeLayersViewModel
        {
            Search = search,
            List = new AdminListContext<ThemeLayer>
            {
                Source = layers.Entries,
                Pager = await shapeFactory.PagerAsync(pager, layers.TotalCount, routeData),
            },
        });
    }

    [Admin("design/layers/add", "ThemeLayersCreate")]
    public async Task<IActionResult> Create(string returnUrl)
        => await CanManageAsync() ? View(new ThemeLayerEditViewModel { ReturnUrl = GetReturnUrl(returnUrl) }) : Forbid();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("design/layers/add", "ThemeLayersCreate")]
    public async Task<IActionResult> CreatePost(ThemeLayerEditViewModel model, [FromQuery] string returnUrl)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        model.ReturnUrl = GetReturnUrl(returnUrl);

        var result = await _layers.AddAsync(model.Name, model.Description);

        if (!result.Succeeded)
        {
            AddErrors(result, nameof(model.Name));

            return View(model);
        }

        await _notifier.SuccessAsync(H["The layer '{0}' is added. Add a condition to say when its widgets show.", result.Id]);

        return RedirectToAction(nameof(Edit), new { layer = result.Id, returnUrl = model.ReturnUrl });
    }

    [Admin("design/layers/edit", "ThemeLayersEdit")]
    public async Task<IActionResult> Edit(string layer, string returnUrl)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        return await _layers.FindToEditAsync(layer) is { } found
            ? ShowEditor(new ThemeLayerEditViewModel { Description = found.Description }, found, returnUrl)
            : NotFound();
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("design/layers/edit", "ThemeLayersEdit")]
    public async Task<IActionResult> EditPost(ThemeLayerEditViewModel model, [FromQuery] string layer, [FromQuery] string returnUrl)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        // Widgets name the layer they are in, so its name stays. Its conditions are saved one by one.
        var result = await _layers.ChangeAsync(layer, changed =>
        {
            changed.Description = model.Description;

            return true;
        });

        if (result is null)
        {
            return NotFound();
        }

        if (!result.Succeeded)
        {
            AddErrors(result, string.Empty);

            return ShowEditor(model, await _layers.FindAsync(layer), returnUrl);
        }

        await _notifier.SuccessAsync(H["The layer '{0}' is saved.", result.Id]);

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }

    // The confirmation dialog posts the values of the link's address as a form.
    [HttpPost]
    [Admin("design/layers/delete", "ThemeLayersDelete")]
    public async Task<IActionResult> Delete(string layer)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        if (await _layers.DeleteAsync(layer) is not { } result)
        {
            return NotFound();
        }

        await _notifier.NotifyAsync(result, H["The layer '{0}' is deleted.", layer]);

        return RedirectToAction(nameof(Index));
    }

    private Task<bool> CanManageAsync()
        => _authorizationService.AuthorizeAsync(User, LayersPermissions.ManageLayers);

    private string GetReturnUrl(string returnUrl)
        => Url.IsLocalUrl(returnUrl) ? returnUrl : null;

    private void AddErrors(ThemeDesignResult result, string key)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(key, error);
        }
    }

    private ViewResult ShowEditor(ThemeLayerEditViewModel model, ThemeLayer layer, string returnUrl)
    {
        model.Layer = layer;
        model.ReturnUrl = GetReturnUrl(returnUrl);
        model.HasSiteWidgetsPage = _siteWidgetsOptions.HasSiteWidgetsPage;
        model.RouteValues = new RouteValueDictionary
        {
            ["area"] = ThemeDesignerFeatures.ThemeDesigner,
            ["controller"] = "ThemeLayerRule",
            ["layer"] = layer.Name,
            ["returnUrl"] = model.ReturnUrl,
        };

        return View(nameof(Edit), model);
    }
}
