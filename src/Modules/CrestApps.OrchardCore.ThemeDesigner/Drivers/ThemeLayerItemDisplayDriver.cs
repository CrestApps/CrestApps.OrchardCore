using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The editor of a layer: its name and description, and its conditions with the rule editor of Orchard Core's Rules, which
/// saves each change of a condition by itself.
/// </summary>
internal sealed class ThemeLayerItemDisplayDriver : DisplayDriver<ThemeProfileItem>
{
    private static readonly LocalizationSource _layerSource = LocalizationSource.Create<ThemeLayerItemDisplayDriver>("The layer");
    private static readonly LocalizationSource _conditionsSource = LocalizationSource.Create<ThemeLayerItemDisplayDriver>("When its widgets show");

    private readonly ThemeLayers _layers;
    private readonly IThemeProfileManager _profileManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public ThemeLayerItemDisplayDriver(
        ThemeLayers layers,
        IThemeProfileManager profileManager,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ThemeLayerItemDisplayDriver> stringLocalizer)
    {
        _layers = layers;
        _profileManager = profileManager;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(ThemeProfileItem item, BuildEditorContext context)
    {
        if (item.Kind != ThemeProfileItemKinds.Layer)
        {
            return null;
        }

        var fields = Initialize<ThemeLayerEditViewModel>("ThemeLayerFields_Edit", model =>
        {
            model.IsNew = context.IsNew;
            model.Name = item.Name;
            model.Description = item.Description;
        }).Location(l => l.Zone("Content", "1").Card(_layerSource, "10"));

        if (context.IsNew)
        {
            return fields;
        }

        if (_layers.Read(item) is not { } layer)
        {
            return Combine(fields, View("ThemeLayerUnavailable_Edit", item).Location("Content:0"));
        }

        var profile = await _httpContextAccessor.GetEditedProfileAsync(_profileManager);
        var rule = new ThemeLayerRuleViewModel
        {
            Rule = layer.LayerRule,
            RouteValues = new RouteValueDictionary
            {
                ["area"] = ThemeDesignerConstants.Features.ThemeDesigner,
                ["controller"] = "ThemeLayerRule",
                ["profileId"] = profile?.ProfileId,
                ["itemId"] = item.ItemId,
                ["returnUrl"] = _httpContextAccessor.HttpContext?.Request.Query["returnUrl"].ToString() is { Length: > 0 } returnUrl ? returnUrl : null,
            },
        };

        return Combine(
            fields,
            View("ThemeLayerConditions_Edit", rule).Location(l => l.Zone("Content", "2").Card(_conditionsSource, "20")),
            View("ThemeLayerConditionsDialog_Edit", rule).Location("Dialogs:1"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ThemeProfileItem item, UpdateEditorContext context)
    {
        if (item.Kind != ThemeProfileItemKinds.Layer)
        {
            return null;
        }

        var model = new ThemeLayerEditViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        item.Description = model.Description;

        // Widgets name the layer they are in, so its name stays, as that of a layer of Orchard Core does.
        if (context.IsNew)
        {
            item.Name = model.Name?.Trim();
            _layers.Write(item, new ThemeLayer());

            if (string.IsNullOrEmpty(item.Name))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["Enter a name for the layer."]);
            }
        }

        return await EditAsync(item, context);
    }

    // The fields are the page's own, so they keep their plain names.
    protected override void BuildPrefix(ThemeProfileItem item, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
