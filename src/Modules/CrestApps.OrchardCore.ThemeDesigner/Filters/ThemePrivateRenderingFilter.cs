using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CrestApps.OrchardCore.ThemeDesigner.Filters;

/// <summary>
/// Works out, before a page is rendered, whether it is for one designer only, for the parts of it that can't wait for the
/// answer.
/// </summary>
internal sealed class ThemePrivateRenderingFilter : IAsyncResultFilter
{
    private readonly ThemePrivateRendering _rendering;

    public ThemePrivateRenderingFilter(ThemePrivateRendering rendering)
    {
        _rendering = rendering;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ViewResult or PageResult or PartialViewResult or ViewComponentResult)
        {
            await _rendering.IsPrivateAsync();
        }

        await next();
    }
}
