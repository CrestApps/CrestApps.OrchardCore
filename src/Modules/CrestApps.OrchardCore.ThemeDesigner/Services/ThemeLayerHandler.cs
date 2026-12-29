using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The rules of layers: a widget is always in a layer its profile has, so taking out one that is used is refused, and so
/// is rolling a widget back into a layer that is gone.
/// </summary>
internal sealed class ThemeLayerHandler : ThemeProfileItemHandlerBase
{
    private readonly ThemeLayers _layers;
    private readonly ThemeWidgets _widgets;

    internal readonly IStringLocalizer S;

    public ThemeLayerHandler(
        ThemeLayers layers,
        ThemeWidgets widgets,
        IStringLocalizer<ThemeLayerHandler> stringLocalizer)
    {
        _layers = layers;
        _widgets = widgets;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task ChangingAsync(ThemeProfileChangingContext context)
    {
        foreach (var item in context.Changed.Where(item => item.Kind == ThemeProfileItemKinds.Layer && !item.Hidden))
        {
            if (string.IsNullOrWhiteSpace(item.Name))
            {
                context.Errors.Add(S["Enter a name for the layer."]);
            }

            if (_layers.Read(item) is { } layer)
            {
                _layers.Write(item, layer);
            }
            else if (!context.ChecksPermissions)
            {
                // A recipe that brings what this site can't use says so. A designer can still restore a version with it.
                context.Errors.Add(S["The conditions of the layer '{0}' can't be read. The feature that brings one of them may be off.", item.Name]);
            }
        }

        var changed = context.Changed.Select(item => item.ItemId).ToHashSet(StringComparer.Ordinal);
        var homeless = context.After
            .OfKind(ThemeProfileItemKinds.Widget)
            .Where(item => !item.Hidden)
            .Select(item => (Item: item, _widgets.Read(item)?.Layer))
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Layer) && context.After.Find(ThemeProfileItemKinds.Layer, entry.Layer) is not { Hidden: false })
            .GroupBy(entry => entry.Layer, StringComparer.OrdinalIgnoreCase);

        foreach (var layer in homeless)
        {
            if (context.Before.Find(ThemeProfileItemKinds.Layer, layer.Key) is not null)
            {
                context.Errors.Add(S["The layer '{0}' can't be taken out, because it has these widgets: {1}. Move them to another layer or take them out first.", layer.Key, string.Join(", ", layer.Select(entry => entry.Item.Name))]);

                continue;
            }

            foreach (var (item, _) in layer.Where(entry => changed.Contains(entry.Item.ItemId)))
            {
                context.Errors.Add(S["'{0}' is in the layer '{1}', which the profile doesn't have. Add a layer by that name first.", item.Name, layer.Key]);
            }
        }

        return Task.CompletedTask;
    }
}
