using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.TagHelpers;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Keeps what is rendered for one designer out of the caches of Razor's own <c>cache</c> and <c>distributed-cache</c>
/// elements, which don't go through Dynamic Cache.
/// </summary>
/// <typeparam name="TTagHelper">The tag helper.</typeparam>
internal sealed class ThemeCacheTagHelperInitializer<TTagHelper> : ITagHelperInitializer<TTagHelper>
    where TTagHelper : CacheTagHelperBase
{
    private readonly ThemePrivateRendering _rendering;

    public ThemeCacheTagHelperInitializer(ThemePrivateRendering rendering)
    {
        _rendering = rendering;
    }

    public void Initialize(TTagHelper helper, ViewContext context)
    {
        // This can't wait for the answer. ThemePrivateRenderingFilter has asked for it on every page; elsewhere the
        // content is rendered instead of cached.
        if (_rendering.Known == false)
        {
            return;
        }

        helper.Enabled = false;

        // The attributes a view has are set after this, so it can turn the cache on again. What it keeps then has a key
        // no other request asks for.
        helper.VaryBy = Guid.NewGuid().ToString("N");
        helper.VaryByHeader = ThemeShapeTrace.Header;
        helper.VaryByUser = true;
    }
}
