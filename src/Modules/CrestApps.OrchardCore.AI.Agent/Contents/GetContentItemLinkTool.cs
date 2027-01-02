using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// AI tool that performs get content item link operations.
/// </summary>
public sealed class GetContentItemLinkTool : AIFunction
{
    /// <summary>
    /// The name constant.
    /// </summary>
    public const string TheName = "getLinkForContentItem";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The unique identifier of the content item, represented as a string (ContentItemId)."
        },
        "type": {
          "type": "string",
          "description": "display gives the page visitors see, or the preview of the draft when the item is not published. preview gives the page of the latest version, its draft included, which only people who may preview content can open. edit gives the editor in the admin.",
          "enum": [
            "display",
            "preview",
            "edit"
          ],
          "default": "display"
        }
      },
      "required": [

        "contentItemId"
      ],
      "additionalProperties": false
    }
    """);
    public override string Name => TheName;

    public override string Description => "Gets the address of a content item: its page, the preview of its draft, or its editor. Give people a preview address only as a preview: visitors cannot open it.";

    public override JsonElement JsonSchema => _jsonSchema;

    /// <summary>
    /// Gets the additional properties for the AI function, such as strict mode configuration.
    /// </summary>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected async override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<GetContentItemLinkTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", TheName);
        }

        if (!arguments.TryGetFirstString("contentItemId", out var contentItemId))
        {
            logger.LogWarning("AI tool '{ToolName}': Unable to find a contentItemId argument in the function arguments.", TheName);

            return "Unable to find a contentItemId argument in the function arguments.";
        }

        // HttpContext may be null when invoked from a background task (e.g., post-session processing).
        var httpContextAccessor = arguments.Services.GetRequiredService<IHttpContextAccessor>();
        var httpContext = httpContextAccessor.HttpContext;

        if (httpContext is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("AI tool '{ToolName}': HttpContext is null (likely running in a background task). Returning content item ID only.", TheName);
            }

            return $"Unable to generate a URL because the request context is not available (background execution). The content item ID is '{contentItemId}'.";
        }

        var linkGenerator = arguments.Services.GetRequiredService<LinkGenerator>();
        var contentManager = arguments.Services.GetRequiredService<IContentManager>();

        var type = arguments.GetFirstValueOrDefault("type", "display");

        var contentItem = type == "preview" ? null : await contentManager.GetAsync(contentItemId);

        // The admin's own Display page is not how the site shows the item, so it is never given as its page or preview.
        if (type != "edit" && contentItem is null)
        {
            var latest = await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

            if (latest is null)
            {
                return $"There is no content item with the ID '{contentItemId}'.";
            }

            var preview = ContentItemPreviewLink.GetUri(httpContext.Request, latest.ContentItemId);

            return latest.Published
                ? preview
                : $"The latest version is a draft, so visitors do not see it. Preview it at {preview}";
        }

        contentItem ??= await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (contentItem is not null)
        {
            var metadata = await contentManager.PopulateAspectAsync<ContentItemMetadata>(contentItem);

            if (type == "edit" && metadata.AdminRouteValues is not null)
            {
                return linkGenerator.GetUriByRouteValues(httpContext, null, metadata.AdminRouteValues);
            }

            else if (type != "edit" && metadata.DisplayRouteValues is not null)
            {
                return linkGenerator.GetUriByRouteValues(httpContext, null, metadata.DisplayRouteValues);
            }
        }

        if (type != "edit")
        {
            return ContentItemPreviewLink.GetUri(httpContext.Request, contentItemId);
        }

        var routeValues = new RouteValueDictionary()
        {
            { "Area", "OrchardCore.Contents" },
            { "Controller", "Admin" },
            { "Action", "Edit" },
            { "contentItemId", contentItemId },
        };

        var link = linkGenerator.GetUriByRouteValues(httpContext, null, routeValues);

        if (string.IsNullOrEmpty(link))
        {
            logger.LogWarning("AI tool '{ToolName}': Unable to generate a link for content item '{ContentItemId}'.", TheName, contentItemId);

            return "Unable to generate a link for the given content item.";
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", TheName);
        }

        return link;
    }
}
