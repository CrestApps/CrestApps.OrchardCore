using CrestApps.Core.Support;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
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
    private readonly ThemeWidgets _widgets;
    private readonly ILogger _logger;

    public ThemeProfileWidgetFilter(
        IThemeProfileContext profileContext,
        ThemeWidgets widgets,
        ILogger<ThemeProfileWidgetFilter> logger)
    {
        _profileContext = profileContext;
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
                await AddAsync(context, widgets);
            }
        }

        await next();
    }

    private async Task AddAsync(ResultExecutingContext context, IReadOnlyList<(ThemeProfileItem Item, ThemeWidget Widget)> widgets)
    {
        // Only resolved here, because building every content display driver is too much for a page without widgets.
        var services = context.HttpContext.RequestServices;
        var ruleService = services.GetRequiredService<IRuleService>();
        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var displayManager = services.GetRequiredService<IContentItemDisplayManager>();
        var updater = services.GetRequiredService<IUpdateModelAccessor>().ModelUpdater;
        var layout = await services.GetRequiredService<ILayoutAccessor>().GetLayoutAsync();

        foreach (var (item, widget) in widgets)
        {
            // Orchard Core's rules are never met without a condition; a widget without one shows everywhere.
            if (widget.Rule is { Conditions.Count: > 0 } rule && !await IsMetAsync(ruleService, rule, item))
            {
                continue;
            }

            if (await _widgets.GetTypeAsync(widget.ContentItem.ContentType) is not { } type ||
                (type.IsSecurable() && !await authorizationService.AuthorizeAsync(context.HttpContext.User, CommonPermissions.ViewContent, widget.ContentItem)))
            {
                continue;
            }

            // The widget that was read is shared between requests.
            var contentItem = widget.ContentItem.Clone();
            var content = await displayManager.BuildDisplayAsync(contentItem, updater);

            content.Classes.Add("widget");
            content.Classes.Add("widget-" + contentItem.ContentType.HtmlClassify());

            var shape = new ThemeProfileWidgetViewModel
            {
                Name = item.Name,
                ShowName = widget.ShowName,
                Zone = widget.Zone,
                Widget = contentItem,
                Content = content,
            };

            shape.Metadata.Name = WidgetName;
            shape.Metadata.Alternates.Add("ThemeProfileWidget__" + contentItem.ContentType);
            shape.Metadata.Alternates.Add("ThemeProfileWidget__Zone__" + widget.Zone);

            context.HttpContext.Items[_addedKey] = null;
            await layout.Zones[widget.Zone].AddAsync(shape, string.Empty);
        }
    }

    // One broken condition, such as a script that fails, must not take every page of the site down.
    private async Task<bool> IsMetAsync(IRuleService ruleService, Rule rule, ThemeProfileItem item)
    {
        try
        {
            return await ruleService.EvaluateAsync(rule);
        }
        catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "A condition of the widget '{Name}' of an appearance profile failed, so the page doesn't show the widget.", item.Name.SanitizeLogValue());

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
