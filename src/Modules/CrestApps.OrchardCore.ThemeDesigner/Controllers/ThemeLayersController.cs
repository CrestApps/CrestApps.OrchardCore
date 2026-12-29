using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.Layers.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// The layers of a profile, and its widgets in the zones of the layout. It is the page Orchard Core's Layers has for the
/// site's own widgets, over the profile instead: nothing here changes what visitors see until the profile is published.
/// </summary>
[Feature(ThemeDesignerConstants.Features.Layers)]
[Admin]
public sealed class ThemeLayersController : Controller
{
    private readonly IThemeProfileManager _profileManager;
    private readonly IThemeProfileItemManager _itemManager;
    private readonly IServiceProvider _serviceProvider;

    public ThemeLayersController(
        IThemeProfileManager profileManager,
        IThemeProfileItemManager itemManager,
        IServiceProvider serviceProvider)
    {
        _profileManager = profileManager;
        _itemManager = itemManager;
        _serviceProvider = serviceProvider;
    }

    [Admin("appearance-customizations/{profileId:length(26)}/layers", "ThemeLayersIndex")]
    public async Task<IActionResult> Index(
        string profileId,
        [FromServices] IDisplayManager<ThemeProfileItemRow> rowDisplayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] IContentDefinitionManager contentDefinitionManager,
        [FromServices] IAuthorizationService authorizationService,
        [FromServices] ILayerService layerService,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] IOptions<ThemeLayersOptions> options)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile || !(await _profileManager.SelectAsync(profileId)).Succeeded)
        {
            return NotFound();
        }

        var returnUrl = Url.Action(nameof(Index), new { profileId });
        var rows = await _itemManager.ListAsync(profileId, show: ThemeProfileItemShow.Profile);
        var layers = rows.Where(row => row.Item is { Kind: ThemeProfileItemKinds.Layer, Hidden: false }).ToArray();
        var layerIds = layers.ToDictionary(row => row.Item.Name, row => row.Item.ItemId, StringComparer.OrdinalIgnoreCase);
        var widgets = rows.Where(row => row.Item is { Kind: ThemeProfileItemKinds.Widget, Hidden: false })
            .Select(row => (Row: row, Widget: Widgets.Read(row.Item)))
            .ToArray();
        var zones = await _serviceProvider.GetRequiredService<ThemeZones>().ListAsync(rows.Select(row => row.Item));
        var model = new ThemeLayersViewModel
        {
            Profile = profile,
            HasLayers = layers.Length > 0,
            WidgetTypes = await contentDefinitionManager.ListWidgetTypesAsync(authorizationService, User),
            UnreadableCount = widgets.Count(entry => entry.Widget is null),
            SiteWidgetCount = (await layerService.GetLayerWidgetsMetadataAsync(index => index.Published)).Count(),
            HasSiteLayersPage = options.Value.HasSiteLayersPage,
            Layers = new AdminListContext<ThemeProfileItemRow>
            {
                Source = layers,
                Actions = await shapeFactory.CreateAsync("ThemeLayersActions", Arguments.From(new { ProfileId = profileId, ReturnUrl = returnUrl })),
            },
        };

        foreach (var row in rows)
        {
            row.ReturnUrl = returnUrl;
        }

        var shown = new List<ThemeLayersZoneViewModel>();

        foreach (var zone in zones.Names)
        {
            var inZone = new List<ThemeLayersWidgetViewModel>();
            double? last = null;

            foreach (var (row, widget) in widgets
                .Where(entry => string.Equals(entry.Widget?.Zone, zone, StringComparison.OrdinalIgnoreCase))
                .OrderBy(entry => entry.Widget.Position)
                .ThenBy(entry => entry.Row.Item.Name, StringComparer.OrdinalIgnoreCase))
            {
                var shape = await rowDisplayManager.BuildDisplayAsync(row, updateModelAccessor.ModelUpdater, OrchardCoreConstants.DisplayType.SummaryAdmin);

                // The card around the row names the zone, also after the widget is dragged to another one, and everything in
                // it is a widget.
                shape.Properties["Checkbox"] = null;

                if (shape.TryGetProperty<Shape>("Tags", out var tags))
                {
                    tags.Remove("ThemeWidgetRow_Zone_SummaryAdmin");
                    tags.Remove("ThemeProfileItemRow_DefaultTags_SummaryAdmin");
                }

                last = widget.Position;
                inZone.Add(new ThemeLayersWidgetViewModel(row.Item.ItemId, layerIds.GetValueOrDefault(widget.Layer ?? string.Empty), shape));
            }

            shown.Add(new ThemeLayersZoneViewModel(zone, inZone, last is null ? 0 : Math.Floor(last.Value) + 1));
        }

        model.Zones = shown;

        return View(model);
    }

    /// <summary>
    /// Moves a widget to a place in a zone. The script of the page calls it after one is dragged.
    /// </summary>
    [HttpPost]
    [Admin("appearance-customizations/{profileId:length(26)}/layers/move", "ThemeLayersMove")]
    public async Task<IActionResult> Move(string profileId, string itemId, string zone, int index)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(zone))
        {
            return BadRequest();
        }

        var changed = Widgets.Place(new ThemeProfileContent((await _profileManager.GetAsync(profileId))?.Items), itemId, zone.Trim(), index);

        if (changed.Count == 0)
        {
            return NotFound();
        }

        // Its new neighbors may get another order too. When one of them can't, none does.
        var result = await _itemManager.SaveAllAsync(profileId, changed);

        return result.Succeeded ? Ok() : Conflict(string.Join(' ', result.Errors));
    }

    // The type is internal, which the constructor of a public controller can't take.
    private ThemeWidgets Widgets
        => _serviceProvider.GetRequiredService<ThemeWidgets>();
}
