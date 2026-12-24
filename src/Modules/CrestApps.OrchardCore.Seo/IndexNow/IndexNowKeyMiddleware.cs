using CrestApps.OrchardCore.Seo.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.IndexNow;

/// <summary>
/// Serves the IndexNow key file at <c>/{key}.txt</c> while IndexNow is on, so search engines can check that the site
/// sent its URLs. It is a middleware rather than a route so a page whose path ends in <c>.txt</c> keeps working.
/// </summary>
internal sealed class IndexNowKeyMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of the <see cref="IndexNowKeyMiddleware"/> class.
    /// </summary>
    /// <param name="next">The next middleware.</param>
    public IndexNowKeyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Serves the key file, or passes the request on.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="siteService">The site service.</param>
    /// <returns>The task.</returns>
    public async Task InvokeAsync(HttpContext context, ISiteService siteService)
    {
        var key = GetRequestedKey(context.Request);

        if (key is not null)
        {
            var settings = await siteService.GetSettingsAsync<IndexNowSettings>();

            if (settings.Enabled && string.Equals(settings.Key, key, StringComparison.Ordinal))
            {
                context.Response.ContentType = "text/plain; charset=utf-8";
                context.Response.Headers.CacheControl = "public, max-age=3600";
                context.Response.Headers["X-Robots-Tag"] = "noindex";

                if (HttpMethods.IsGet(context.Request.Method))
                {
                    await context.Response.WriteAsync(settings.Key, context.RequestAborted);
                }

                return;
            }
        }

        await _next(context);
    }

    /// <summary>
    /// Gets the key a request asks for: a GET or HEAD of <c>/{key}.txt</c> at the root of the tenant.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    internal static string GetRequestedKey(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return null;
        }

        var path = request.Path.Value;

        if (path is null || path.Length < 13 || path[0] != '/' || !path.EndsWith(".txt", StringComparison.Ordinal) || path.IndexOf('/', 1) >= 0)
        {
            return null;
        }

        var key = path[1..^4];

        return IndexNowSettings.IsValidKey(key) ? key : null;
    }
}
