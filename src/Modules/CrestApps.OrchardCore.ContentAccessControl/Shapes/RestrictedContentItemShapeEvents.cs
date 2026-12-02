using CrestApps.OrchardCore.ContentAccessControl.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Implementation;

namespace CrestApps.OrchardCore.ContentAccessControl.Shapes;

/// <summary>
/// Orchard Core's <c>ContentItem</c> shape (<c>{% shape "ContentItem", handle: "alias:members-area" %}</c>,
/// <c>&lt;shape type="ContentItem" handle="..." /&gt;</c>) loads the published item its <c>Handle</c> or <c>Alias</c>
/// names and renders it with no check. Before it is processed, the handle is resolved and checked: when the reader may
/// not open the item, the handle and alias are cleared, so the shape renders nothing.
/// </summary>
internal sealed class RestrictedContentItemShapeEvents : IShapeDisplayEvents
{
    /// <summary>
    /// The type of Orchard Core's shape.
    /// </summary>
    public const string ShapeType = "ContentItem";

    private const string HandleProperty = "Handle";
    private const string AliasProperty = "Alias";

    public async Task DisplayingAsync(ShapeDisplayContext context)
    {
        if (context?.Shape is not { } shape || !string.Equals(shape.Metadata?.Type, ShapeType, StringComparison.Ordinal))
        {
            return;
        }

        var handle = Property(shape.Properties, HandleProperty);

        if (string.IsNullOrEmpty(handle))
        {
            handle = Property(shape.Properties, AliasProperty);
        }

        if (string.IsNullOrEmpty(handle) || context.ServiceProvider is not { } services)
        {
            return;
        }

        var contentItemId = await services.GetRequiredService<IContentHandleManager>().GetContentItemIdAsync(handle);

        if (string.IsNullOrEmpty(contentItemId) || await services.GetRequiredService<ContentAccessReadableItems>().GetAsync(contentItemId) is not null)
        {
            return;
        }

        shape.Properties[HandleProperty] = null;
        shape.Properties[AliasProperty] = null;
    }

    public Task DisplayedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;

    public Task DisplayingFinalizedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;

    private static string Property(IDictionary<string, object> properties, string name)
        => properties is not null && properties.TryGetValue(name, out var value) ? value as string : null;
}
