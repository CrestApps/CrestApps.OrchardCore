using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Represents the unpublish content tool.
/// </summary>
public sealed class UnpublishContentTool : AIFunction
{
    public const string TheName = "unpublishContentItem";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The unique identifier of the content item, represented as a string (ContentItemId)."
        }
      },
      "required": [
        "contentItemId"
      ],
      "additionalProperties": false
    }
    """);

    public override string Name => TheName;

    public override string Description => "Changes the status of a published content item to draft, making it editable without being publicly visible.";

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ArgumentNullException.ThrowIfNull(arguments.Services);

        // Nobody signed in means no, before the item is looked up, so the answer says nothing about it.
        if (AgentToolAuthorization.GetCaller(arguments.Services) is null)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var logger = arguments.Services.GetRequiredService<ILogger<UnpublishContentTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", TheName);
        }

        var contentManager = arguments.Services.GetRequiredService<IContentManager>();

        if (!arguments.TryGetFirstString("contentItemId", out var contentItemId))
        {
            logger.LogWarning("AI tool '{ToolName}': Unable to find a contentItemId argument in the function arguments.", TheName);

            return "Unable to find a contentItemId argument in the function arguments.";
        }

        // The content manager unpublishes from the latest version, which finds the published one; given the published
        // version of an item that also has a draft, it throws "Not the latest version".
        var contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (contentItem is null)
        {
            logger.LogWarning("AI tool '{ToolName}': Unable to find a content item with ContentItemId '{ContentItemId}'.", TheName, contentItemId);

            return $"Unable to find a content item that match the ContentItemId: {contentItemId}";
        }

        // The permission the Unpublish action of the Content Items page checks, on the same version.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, CommonPermissions.PublishContent, contentItem))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!contentItem.Published && await contentManager.GetAsync(contentItemId, VersionOptions.Published) is null)
        {
            return $"Nothing was changed: the content item {contentItemId} is not published.";
        }

        await contentManager.UnpublishAsync(contentItem);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", TheName);
        }

        return "Content item was successfully unpublished";
    }
}
