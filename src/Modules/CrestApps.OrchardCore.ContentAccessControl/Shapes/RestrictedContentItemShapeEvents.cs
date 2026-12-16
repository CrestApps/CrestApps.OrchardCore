using CrestApps.OrchardCore.ContentAccessControl.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl.Shapes;

/// <summary>
/// Orchard Core's <c>ContentItem</c> shape (<c>{% shape "ContentItem", handle: "alias:members-area" %}</c>,
/// <c>&lt;shape type="ContentItem" handle="..." /&gt;</c>) loads the published item its <c>Handle</c> or <c>Alias</c>
/// names and renders it with no check. Before it is processed, the handle is resolved and checked: when the reader may
/// not open the item, or the check fails (Orchard Core logs and swallows an error here and would render the item), the
/// handle and alias are cleared, so the shape renders nothing.
/// </summary>
internal sealed class RestrictedContentItemShapeEvents : IShapeDisplayEvents
{
    /// <summary>
    /// The type of Orchard Core's shape.
    /// </summary>
    public const string ShapeType = "ContentItem";

    private const string HandleProperty = "Handle";
    private const string AliasProperty = "Alias";

    private readonly ILogger _logger;

    public RestrictedContentItemShapeEvents(ILogger<RestrictedContentItemShapeEvents> logger)
    {
        _logger = logger;
    }

    public async Task DisplayingAsync(ShapeDisplayContext context)
    {
        if (context?.Shape is not { } shape || !IsContentItemShape(shape.Metadata?.Type))
        {
            return;
        }

        var handle = Property(shape.Properties, HandleProperty);

        if (string.IsNullOrEmpty(handle))
        {
            handle = Property(shape.Properties, AliasProperty);
        }

        if (string.IsNullOrEmpty(handle))
        {
            return;
        }

        try
        {
            if (await IsReadableAsync(context.ServiceProvider, handle))
            {
                return;
            }
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            _logger.LogError(ex, "The item a ContentItem shape names by its handle could not be checked against the reader's roles; the shape renders nothing.");
        }

        shape.Properties[HandleProperty] = null;
        shape.Properties[AliasProperty] = null;
    }

    public Task DisplayedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;

    public Task DisplayingFinalizedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;

    /// <summary>
    /// Whether a shape type is Orchard Core's <c>ContentItem</c> shape as its shape table finds it: the name in any case,
    /// or an alternate of it (<c>ContentItem__Teaser</c>), which falls back to it.
    /// </summary>
    /// <param name="shapeType">The shape type.</param>
    /// <returns>Whether it is the <c>ContentItem</c> shape.</returns>
    internal static bool IsContentItemShape(string shapeType)
        => shapeType is not null &&
            (string.Equals(shapeType, ShapeType, StringComparison.OrdinalIgnoreCase) ||
            shapeType.StartsWith(ShapeType + "__", StringComparison.OrdinalIgnoreCase));

    // A handle that names no item renders nothing anyway.
    private static async Task<bool> IsReadableAsync(IServiceProvider services, string handle)
    {
        ArgumentNullException.ThrowIfNull(services);

        var contentItemId = await services.GetRequiredService<IContentHandleManager>().GetContentItemIdAsync(handle);

        return string.IsNullOrEmpty(contentItemId) || await services.GetRequiredService<ContentAccessReadableItems>().GetAsync(contentItemId) is not null;
    }

    private static string Property(IDictionary<string, object> properties, string name)
        => properties is not null && properties.TryGetValue(name, out var value) ? value as string : null;
}
