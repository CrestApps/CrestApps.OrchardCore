using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DynamicCache;
using OrchardCore.Environment.Cache;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Leaves the cached parts of pages alone while a designer previews a profile, and on the marked copy of a page the
/// previewer reads: they don't see what visitors get from the cache, and visitors never get what is rendered for them.
/// </summary>
internal sealed class ThemePreviewDynamicCacheService : IDynamicCacheService
{
    private readonly IDynamicCacheService _inner;
    private readonly IServiceProvider _serviceProvider;

    public ThemePreviewDynamicCacheService(
        IDynamicCacheService inner,
        IServiceProvider serviceProvider)
    {
        _inner = inner;
        _serviceProvider = serviceProvider;
    }

    public async Task<string> GetCachedValueAsync(CacheContext context)
        => await IsForDesignerAsync() ? null : await _inner.GetCachedValueAsync(context);

    public async Task SetCachedValueAsync(CacheContext context, string value)
    {
        if (!await IsForDesignerAsync())
        {
            await _inner.SetCachedValueAsync(context, value);
        }
    }

    public Task TagRemovedAsync(string tag, IEnumerable<string> keys)
        => _inner.TagRemovedAsync(tag, keys);

    // Looked up when it is needed: the profile context uses the tag cache, which tells this service about removed tags.
    private async Task<bool> IsForDesignerAsync()
        => await _serviceProvider.GetRequiredService<ThemeShapeTrace>().GetIdAsync() is not null ||
            await _serviceProvider.GetRequiredService<IThemeProfileContext>().GetActiveAsync() is { IsPreview: true };
}
