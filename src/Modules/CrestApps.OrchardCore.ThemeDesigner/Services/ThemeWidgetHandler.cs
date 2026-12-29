using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The rules of widgets: someone needs the same permissions for the widget's content type as they would to write and
/// publish such content anywhere else. A widget whose type is gone is kept, and shows again when the type is back.
/// </summary>
internal sealed class ThemeWidgetHandler : ThemeProfileItemHandlerBase
{
    private readonly ThemeWidgets _widgets;
    private readonly ThemeZones _zones;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public ThemeWidgetHandler(
        ThemeWidgets widgets,
        ThemeZones zones,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ThemeWidgetHandler> stringLocalizer)
    {
        _widgets = widgets;
        _zones = zones;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override async Task ChangingAsync(ThemeProfileChangingContext context)
    {
        IReadOnlyList<string> zones = null;

        foreach (var item in context.Changed.Where(item => item.Kind == ThemeProfileItemKinds.Widget && !item.Hidden))
        {
            if (string.IsNullOrWhiteSpace(item.Name))
            {
                context.Errors.Add(S["Enter a name for the widget."]);
            }

            if (_widgets.Read(item) is not { } widget)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(widget.Zone))
            {
                context.Errors.Add(S["Choose the zone '{0}' goes in.", item.Name]);
            }
            else
            {
                // A layout finds its zones by their exact name.
                zones ??= (await _zones.ListAsync(context.After.Items)).Names;

                var typed = widget.Zone.Trim();
                var zone = zones.FirstOrDefault(name => string.Equals(name, typed, StringComparison.OrdinalIgnoreCase)) ?? typed;

                if (zone != widget.Zone)
                {
                    widget.Zone = zone;
                    _widgets.Write(item, widget);
                }
            }

            if (string.IsNullOrWhiteSpace(widget.Layer))
            {
                context.Errors.Add(S["Choose the layer '{0}' is in.", item.Name]);
            }
        }

        if (!context.ChecksPermissions)
        {
            return;
        }

        await CheckAsync(
            context.Changed,
            CommonPermissions.EditContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to change '{0}', because you may not edit content of the type '{1}'.", name, type]));
        await CheckAsync(
            GetRemoved(context.Before, context.After),
            CommonPermissions.EditContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to take out '{0}', because you may not edit content of the type '{1}'.", name, type]));
    }

    /// <inheritdoc />
    public override Task DeletingAsync(ThemeProfileChangingContext context)
        => !context.ChecksPermissions ? Task.CompletedTask : CheckAsync(
            context.Before.Items,
            CommonPermissions.EditContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to delete '{0}', because you may not edit content of the type '{1}'.", name, type]));

    /// <inheritdoc />
    public override async Task PublishingAsync(ThemeProfilePublishingContext context)
    {
        if (!context.ChecksPermissions)
        {
            return;
        }

        await CheckAsync(
            context.After.Items.Where(item => context.Before.FindById(item.ItemId)?.GetFingerprint() != item.GetFingerprint()),
            CommonPermissions.PublishContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to publish '{0}', because you may not publish content of the type '{1}'.", name, type]));

        // Visitors stop seeing these, which takes the same permission as unpublishing content.
        await CheckAsync(
            GetRemoved(context.Before, context.After),
            CommonPermissions.PublishContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to take '{0}' off the site, because you may not publish content of the type '{1}'.", name, type]));
    }

    private static IEnumerable<ThemeProfileItem> GetRemoved(ThemeProfileContent before, ThemeProfileContent after)
        => before.Items.Where(item => after.FindById(item.ItemId) is null);

    private async Task CheckAsync(IEnumerable<ThemeProfileItem> items, Permission permission, Action<string, string> refuse)
    {
        foreach (var item in items.Where(item => item.Kind == ThemeProfileItemKinds.Widget && !item.Hidden))
        {
            if (_widgets.Read(item) is { } widget &&
                await _widgets.GetTypeAsync(widget.ContentItem.ContentType) is { } type &&
                !await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, permission, widget.ContentItem))
            {
                refuse(item.Name, type.DisplayName);
            }
        }
    }
}
