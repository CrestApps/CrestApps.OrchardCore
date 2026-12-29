using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.Environment.Cache;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Tags every cached shape, and every cache block a shape is rendered in, so they are rendered again when the site shows
/// another profile. A profile can bring a template for any of them. It runs before Dynamic Cache looks a shape up.
/// </summary>
internal sealed class ThemeProfileCacheEvents : IShapeDisplayEvents
{
    private readonly ICacheScopeManager _cacheScopeManager;

    public ThemeProfileCacheEvents(ICacheScopeManager cacheScopeManager)
    {
        _cacheScopeManager = cacheScopeManager;
    }

    public Task DisplayingAsync(ShapeDisplayContext context)
    {
        if (context.Shape.Metadata.IsCached)
        {
            context.Shape.Metadata.Cache().AddTag(ThemeProfileContext.PublishedCacheTag);
        }

        // Nothing happens when no cache block is open.
        _cacheScopeManager.AddDependencies(ThemeProfileContext.PublishedCacheTag);

        return Task.CompletedTask;
    }

    public Task DisplayedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;

    public Task DisplayingFinalizedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;
}
