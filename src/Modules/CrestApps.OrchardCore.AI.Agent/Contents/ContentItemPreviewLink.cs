using CrestApps.Core.AI.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// The address where a person who may preview content sees the latest version of a content item as the site shows it, its
/// draft included. The item's own address shows the published version only, and answers 404 when there is none.
/// </summary>
internal static class ContentItemPreviewLink
{
    /// <summary>
    /// Gets the path of the preview on this site.
    /// </summary>
    /// <param name="contentItemId">The ID of the content item.</param>
    /// <returns>The path, without the site's own prefix.</returns>
    public static string GetPath(string contentItemId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentItemId);

        return $"/Contents/ContentItems/{Uri.EscapeDataString(contentItemId.Trim())}/Preview";
    }

    /// <summary>
    /// Gets the whole address of the preview.
    /// </summary>
    /// <param name="request">The current request.</param>
    /// <param name="contentItemId">The ID of the content item.</param>
    /// <returns>The address.</returns>
    public static string GetUri(HttpRequest request, string contentItemId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase, GetPath(contentItemId));
    }

    /// <summary>
    /// Reads which page a call is about: the preview of the item its <c>contentItemId</c> argument names, or else its
    /// <c>path</c> argument, or else the home page.
    /// </summary>
    /// <param name="arguments">The arguments of the tool invocation.</param>
    /// <returns>The path.</returns>
    public static string ReadPath(AIFunctionArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (arguments.TryGetFirstString("contentItemId", out var contentItemId) && !string.IsNullOrWhiteSpace(contentItemId))
        {
            return GetPath(contentItemId);
        }

        return arguments.TryGetFirstString("path", out var path) && !string.IsNullOrWhiteSpace(path) ? path.Trim() : "/";
    }
}
