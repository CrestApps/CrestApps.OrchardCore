using CrestApps.Core.Support;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Layout;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Theming;
using OrchardCore.Layers.Models;
using OrchardCore.Layers.ViewModels;
using OrchardCore.Modules;
using OrchardCore.Mvc.Utilities;
using OrchardCore.Rules;
using OrchardCore.Rules.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Filters;

/// <summary>
/// Puts the widgets of the profile a page is rendered with in the zones of the layout, on the front end only. It does what
/// Orchard Core's Layers does for the site's own widgets, and works next to it.
/// </summary>
internal sealed class ThemeProfileWidgetFilter : IAsyncResultFilter
{
    private const string WidgetName = "ThemeProfileWidget";

    private static readonly object _addedKey = new();

    private readonly IThemeProfileContext _profileContext;
    private readonly ThemeLayers _layers;
    private readonly ThemeWidgets _widgets;
    private readonly ILogger _logger;

    public ThemeProfileWidgetFilter(
        IThemeProfileContext profileContext,
        ThemeLayers layers,
        ThemeWidgets widgets,
        ILogger<ThemeProfileWidgetFilter> logger)
    {
        _profileContext = profileContext;
        _layers = layers;
        _widgets = widgets;
        _logger = logger;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ViewResult or PageResult)
        {
            // An error page can reuse the layout of the page that failed, for another address.
            if (context.HttpContext.Items.Remove(_addedKey))
            {
                await RemoveAsync(context.HttpContext.RequestServices);
            }

            if (!AdminAttribute.IsApplied(context.HttpContext) &&
                await _profileContext.GetActiveAsync() is { } profile &&
                _widgets.List(profile.Content) is { Count: > 0 } widgets &&
                !await UsesAdminThemeAsync(context.HttpContext.RequestServices))
            {
                await AddAsync(context, await _layers.GetRulesAsync(), widgets);
            }
        }

        await next();
    }

    private async Task AddAsync(ResultExecutingContext context, IReadOnlyDictionary<string, Rule> layers, IReadOnlyList<(ThemeProfileItem Item, ThemeWidget Widget)> widgets)
    {
        // Only resolved here, because building every content display driver is too much for a page without widgets.
        var services = context.HttpContext.RequestServices;
        var ruleService = services.GetRequiredService<IRuleService>();
        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var displayManager = services.GetRequiredService<IContentItemDisplayManager>();
        var updater = services.GetRequiredService<IUpdateModelAccessor>().ModelUpdater;
        var layout = await services.GetRequiredService<ILayoutAccessor>().GetLayoutAsync();
        var shows = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (var (item, widget) in widgets)
        {
            if (string.IsNullOrEmpty(widget.Layer) || !layers.TryGetValue(widget.Layer, out var rule))
            {
                continue;
            }

            if (!shows.TryGetValue(widget.Layer, out var isShown))
            {
                shows[widget.Layer] = isShown = await IsMetAsync(ruleService, rule, widget.Layer);
            }

            if (!isShown ||
                await _widgets.GetTypeAsync(widget.ContentItem.ContentType) is not { } type ||
                (type.IsSecurable() && !await authorizationService.AuthorizeAsync(context.HttpContext.User, CommonPermissions.ViewContent, widget.ContentItem)))
            {
                continue;
            }

            // The widget that was read is shared between requests.
            var contentItem = widget.ContentItem.Clone();
            contentItem.DisplayText = item.Name;

            var content = await displayManager.BuildDisplayAsync(contentItem, updater);

            content.Classes.Add("widget");
            content.Classes.Add("widget-" + contentItem.ContentType.HtmlClassify());

            // The shape and alternates of Orchard Core's own layers, so what a theme does with their widgets applies.
            var wrapper = new WidgetWrapper
            {
                Widget = contentItem,
                Content = content,
                LayerMetadata = new LayerMetadata
                {
                    Layer = widget.Layer,
                    Zone = widget.Zone,
                    Position = widget.Position,
                    RenderTitle = widget.ShowName,
                },
            };

            wrapper.Metadata.Name = WidgetName;
            wrapper.Metadata.Alternates.Add("Widget_Wrapper__" + contentItem.ContentType);
            wrapper.Metadata.Alternates.Add("Widget_Wrapper__Zone__" + widget.Zone);

            context.HttpContext.Items[_addedKey] = null;
            await layout.Zones[widget.Zone].AddAsync(wrapper, string.Empty);
        }
    }

    // One broken condition, such as a script that fails, must not take every page of the site down.
    private async Task<bool> IsMetAsync(IRuleService ruleService, Rule rule, string layer)
    {
        try
        {
            return await ruleService.EvaluateAsync(rule);
        }
        catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "A condition of the layer '{Name}' failed, so the page doesn't show the widgets of the appearance profile in it.", layer.SanitizeLogValue());

            return false;
        }
    }

    private static async Task RemoveAsync(IServiceProvider services)
    {
        var layout = await services.GetRequiredService<ILayoutAccessor>().GetLayoutAsync();

        foreach (var zone in layout.Properties.Values.OfType<Shape>())
        {
            while (zone.Named(WidgetName) is not null)
            {
                zone.Remove(WidgetName);
            }
        }
    }

    // Pages such as the login page use the admin's theme without being part of the admin.
    private static async Task<bool> UsesAdminThemeAsync(IServiceProvider services)
        => (await services.GetRequiredService<IThemeManager>().GetThemeAsync())?.Id is { } theme &&
            theme == await services.GetRequiredService<IAdminThemeService>().GetAdminThemeNameAsync();
}
