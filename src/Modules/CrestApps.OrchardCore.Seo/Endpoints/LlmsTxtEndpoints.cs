using CrestApps.OrchardCore.Seo.LlmsTxt;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Modules.FileProviders;

namespace CrestApps.OrchardCore.Seo.Endpoints;

/// <summary>
/// Maps <c>/llms.txt</c> and <c>/llms-full.txt</c> at the root of the tenant. A physical file of the same name in the
/// site's static files wins, as it does for Orchard Core's <c>robots.txt</c>.
/// </summary>
internal static class LlmsTxtEndpoints
{
    /// <summary>
    /// The file name of the index.
    /// </summary>
    public const string IndexFileName = "llms.txt";

    /// <summary>
    /// The file name of the full file.
    /// </summary>
    public const string FullFileName = "llms-full.txt";

    private const string ContentType = "text/plain; charset=utf-8";

    /// <summary>
    /// Maps the endpoints.
    /// </summary>
    /// <param name="routes">The endpoint route builder.</param>
    /// <returns>The endpoint route builder.</returns>
    public static IEndpointRouteBuilder MapLlmsTxtEndpoints(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);

        routes.MapGet("/" + IndexFileName, (HttpContext httpContext, [FromServices] LlmsTxtService service, [FromServices] IStaticFileProvider staticFiles)
            => ServeAsync(httpContext, service, staticFiles, LlmsTxtVariant.Index, IndexFileName));

        routes.MapGet("/" + FullFileName, (HttpContext httpContext, [FromServices] LlmsTxtService service, [FromServices] IStaticFileProvider staticFiles)
            => ServeAsync(httpContext, service, staticFiles, LlmsTxtVariant.Full, FullFileName));

        return routes;
    }

    private static async Task<IResult> ServeAsync(
        HttpContext httpContext,
        LlmsTxtService service,
        IStaticFileProvider staticFiles,
        LlmsTxtVariant variant,
        string fileName)
    {
        var file = staticFiles.GetFileInfo(fileName);

        if (file.Exists && !file.IsDirectory)
        {
            return Results.Stream(file.CreateReadStream(), ContentType, lastModified: file.LastModified);
        }

        var built = await service.GetAsync(variant, httpContext.RequestAborted);

        if (built is null)
        {
            return Results.NotFound();
        }

        var headers = httpContext.Response.Headers;

        headers.ETag = built.ETag;
        headers.CacheControl = "public, max-age=300";
        headers.LastModified = built.BuiltUtc.ToString("R");

        // The file is for agents; search engines should list the pages it points at, not the file.
        headers["X-Robots-Tag"] = "noindex";

        if (httpContext.Request.Headers.IfNoneMatch.Any(value => value == built.ETag))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        return Results.Text(built.Content, ContentType);
    }
}
