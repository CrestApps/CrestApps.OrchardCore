using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The editor of a widget: where it goes, and its content with the editor of its content type.
/// </summary>
internal sealed class ThemeWidgetItemDisplayDriver : DisplayDriver<ThemeProfileItem>
{
    // Keeps the fields of the content apart from the page's own.
    private const string ContentPrefix = "Widget";

    private static readonly LocalizationSource _widgetSource = LocalizationSource.Create<ThemeWidgetItemDisplayDriver>("The widget");
    private static readonly LocalizationSource _contentSource = LocalizationSource.Create<ThemeWidgetItemDisplayDriver>("What it shows");

    private readonly ThemeWidgets _widgets;
    private readonly ThemeZones _zones;
    private readonly ThemeLayers _layers;
    private readonly IThemeProfileManager _profileManager;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IContentItemDisplayManager _contentItemDisplayManager;

    internal readonly IStringLocalizer S;

    public ThemeWidgetItemDisplayDriver(
        ThemeWidgets widgets,
        ThemeZones zones,
        ThemeLayers layers,
        IThemeProfileManager profileManager,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IContentItemDisplayManager contentItemDisplayManager,
        IStringLocalizer<ThemeWidgetItemDisplayDriver> stringLocalizer)
    {
        _widgets = widgets;
        _zones = zones;
        _layers = layers;
        _profileManager = profileManager;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _contentItemDisplayManager = contentItemDisplayManager;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(ThemeProfileItem item, BuildEditorContext context)
    {
        if (item.Kind != ThemeProfileItemKinds.Widget)
        {
            return null;
        }

        var widget = _widgets.Read(item);

        if (widget is null && context.IsNew)
        {
            // The 'Add' dialog names the type in the address.
            var model = new ThemeWidgetEditViewModel();
            await context.Updater.TryUpdateModelAsync(model, Prefix, m => m.WidgetType);
            widget = await CreateAsync(model.WidgetType, null);
        }

        if (widget is null || await _widgets.GetTypeAsync(widget.ContentItem.ContentType) is not { } type)
        {
            return Initialize<ThemeWidgetEditViewModel>("ThemeWidgetUnavailable_Edit", model =>
            {
                model.IsNew = context.IsNew;
                model.WidgetType = widget?.ContentItem.ContentType;
            }).Location("Content:1");
        }

        if (!await CanEditAsync(widget))
        {
            return ShowForbidden(type.DisplayName);
        }

        var editor = await _contentItemDisplayManager.BuildEditorAsync(widget.ContentItem, context.Updater, context.IsNew, string.Empty, ContentPrefix);

        return Show(item, widget, type.DisplayName, editor, context.IsNew);
    }

    public override async Task<IDisplayResult> UpdateAsync(ThemeProfileItem item, UpdateEditorContext context)
    {
        if (item.Kind != ThemeProfileItemKinds.Widget)
        {
            return null;
        }

        var model = new ThemeWidgetEditViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var widget = context.IsNew ? await CreateAsync(model.WidgetType, model.WidgetId) : _widgets.Read(item);

        if (widget is null || await _widgets.GetTypeAsync(widget.ContentItem.ContentType) is not { } type)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.WidgetType), S["There is no such type of widget."]);

            return await EditAsync(item, context);
        }

        if (!await CanEditAsync(widget))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.WidgetType), S["You may not edit content of the type '{0}'.", type.DisplayName]);

            return ShowForbidden(type.DisplayName);
        }

        item.Name = model.Name?.Trim();
        item.Description = model.Description;
        widget.Layer = model.Layer?.Trim();
        widget.Zone = model.Zone?.Trim();
        widget.Position = model.Position ?? _widgets.GetLastPosition(
            new ThemeProfileContent((await _httpContextAccessor.GetEditedProfileAsync(_profileManager))?.Items),
            item.ItemId,
            widget.Zone);
        widget.ShowName = model.ShowName;

        if (string.IsNullOrEmpty(item.Name))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["Enter a name for the widget."]);
        }

        if (string.IsNullOrEmpty(widget.Zone))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Zone), S["Choose the zone the widget goes in."]);
        }

        if (string.IsNullOrEmpty(widget.Layer))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Layer), S["Choose the layer the widget is in."]);
        }

        var editor = await _contentItemDisplayManager.UpdateEditorAsync(widget.ContentItem, context.Updater, context.IsNew, string.Empty, ContentPrefix);
        widget.ContentItem.DisplayText = item.Name;

        // The checks a content item gets before it is saved, which is never done with this one.
        if (context.Updater.ModelState.IsValid && await _contentManager.ValidateAsync(widget.ContentItem) is { Succeeded: false } result)
        {
            foreach (var error in result.Errors)
            {
                context.Updater.ModelState.AddModelError(ContentPrefix, error.ErrorMessage);
            }
        }

        _widgets.Write(item, widget);

        return Show(item, widget, type.DisplayName, editor, context.IsNew);
    }

    // What the widget shows is content like any other, so it takes the same permission to see it in an editor.
    private Task<bool> CanEditAsync(ThemeWidget widget)
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, CommonPermissions.EditContent, widget.ContentItem);

    private ShapeResult ShowForbidden(string typeName)
        => Initialize<ThemeWidgetEditViewModel>("ThemeWidgetUnavailable_Edit", model =>
        {
            model.IsForbidden = true;
            model.TypeName = typeName;
        }).Location("Content:1");

    // The fields are the page's own, so they keep their plain names.
    protected override void BuildPrefix(ThemeProfileItem item, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private CombinedResult Show(ThemeProfileItem item, ThemeWidget widget, string typeName, IShape editor, bool isNew)
    {
        // The buttons that save a draft or publish a content item: this one is saved with the page.
        editor.Properties.Remove("Actions");

        return Combine(
            Initialize<ThemeWidgetEditViewModel>("ThemeWidgetFields_Edit", async model =>
            {
                model.IsNew = isNew;
                model.Name = item.Name;
                model.Description = item.Description;
                model.WidgetType = widget.ContentItem.ContentType;
                model.WidgetId = widget.ContentItem.ContentItemId;
                model.TypeName = typeName;
                model.Zone = widget.Zone;
                model.Position = isNew ? null : widget.Position;
                model.ShowName = widget.ShowName;
                model.Layer = widget.Layer;

                var profile = await _httpContextAccessor.GetEditedProfileAsync(_profileManager);

                var zones = await _zones.GetZonesAsync(profile?.Items);

                model.Zones = zones.Shown;
                model.ZonesNotShown = zones.NotShown;
                model.IsZoneShown = string.IsNullOrEmpty(widget.Zone) || zones.IsShown(widget.Zone);
                model.LeavesOutFooterWidgets = StarterDesignFooter.LeavesOutWidgets(profile?.StarterDesign);
                model.Layers = await _layers.GetNamesAsync();
            }).Location(l => l.Zone("Content", "1").Card(_widgetSource, "10")),
            Initialize<ThemeNestedEditorViewModel>("ThemeNestedEditor_Edit", model => model.Editor = editor)
                .Location(l => l.Zone("Content", "2").Card(_contentSource, "20")));
    }

    private async Task<ThemeWidget> CreateAsync(string contentType, string widgetId)
    {
        if (await _widgets.GetTypeAsync(contentType) is null)
        {
            return null;
        }

        var contentItem = await _contentManager.NewAsync(contentType);

        // A new widget keeps its identifier when the page shows an error, because files attached to it are kept by it. It
        // is never that of a content item, whose files aren't the widget's.
        if (!string.IsNullOrEmpty(widgetId) &&
            widgetId.Length == contentItem.ContentItemId.Length &&
            widgetId.All(char.IsAsciiLetterOrDigit) &&
            await _contentManager.GetAsync(widgetId, VersionOptions.Latest) is null)
        {
            contentItem.ContentItemId = widgetId;
        }

        return new ThemeWidget { ContentItem = contentItem };
    }
}
