using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.AI.Agent.Menus;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Represents the publish content tool.
/// </summary>
public sealed class PublishContentTool : AIFunction
{
    public const string TheName = "publishContentItem";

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

    public override string Description => "Publishes the draft version of a content item, making it the active published version.";

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<PublishContentTool>>();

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

        var contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.Draft);

        if (contentItem is null)
        {
            logger.LogWarning("AI tool '{ToolName}': Unable to find a content item with ContentItemId '{ContentItemId}'.", TheName, contentItemId);

            return $"Unable to find a content item that match the ContentItemId: {contentItemId}";
        }

        // The items of a menu go live together, so the answer names them.
        IReadOnlyList<string> menuChanges = [];
        IReadOnlyList<string> unpublishedLinks = [];

        if (MenuContent.IsMenu(await arguments.Services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(contentItem.ContentType)))
        {
            menuChanges = await MenuPublishCheck.GetPendingChangesAsync(arguments.Services, contentItem);
            unpublishedLinks = await MenuPublishCheck.GetUnpublishedLinksAsync(arguments.Services, contentItem.ContentItemId, NestedContentItemTree.ToJson(arguments.Services, contentItem), cancellationToken);
        }

        if (!await contentManager.PublishAsync(contentItem))
        {
            return "Nothing was published: a publishing rule of the site stopped it. The content item is still a draft.";
        }

        // The site shows the change right away, to the next tool call as well as to a visitor.
        await AgentToolSession.CommitAsync(arguments, cancellationToken);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", TheName);
        }

        var result = "Content item was successfully published";

        if (menuChanges.Count > 0)
        {
            result += $". These changes of the menu are live now: {string.Join(", ", menuChanges)}";
        }

        if (unpublishedLinks.Count > 0)
        {
            result += $". These links answer 404 to visitors until their pages are published: {string.Join(", ", unpublishedLinks)}. Publish the pages, or take the links out";
        }

        return result;
    }
}
