using CrestApps.OrchardCore.Theming.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;

namespace CrestApps.OrchardCore.Theming.Endpoints;

/// <summary>
/// Serves the stylesheet of the color schemes. Every page of the site needs it and it holds only colors, fonts and
/// sizes, so it is public. A request that names the current version is kept by the browser for a year; pages link to that
/// version, so a change shows on the next page.
/// </summary>
internal static class ThemeSchemeStylesheetEndpoint
{
    public static IEndpointRouteBuilder MapThemeSchemeStylesheet(this IEndpointRouteBuilder routes)
    {
        routes.MapGet(ThemeSchemeService.StylesheetPath, HandleAsync)
            .AllowAnonymous();

        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext httpContext, ThemeSchemeService schemes)
    {
        var (css, version) = await schemes.GetStylesheetAsync();
        var requested = httpContext.Request.Query["v"].ToString();

        httpContext.Response.Headers[HeaderNames.CacheControl] = string.Equals(requested, version, StringComparison.Ordinal)
            ? "public, max-age=31536000, immutable"
            : "no-cache";

        return Results.Text(css, "text/css; charset=utf-8");
    }
}
