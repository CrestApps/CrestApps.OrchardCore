using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.AuditTrail;
using OrchardCore.AuditTrail.Services;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.AI.Agent.AuditTrail;

/// <summary>
/// Brings a deleted content item back from the version an audit trail event kept, as the Restore action of the audit
/// trail's content event does: the item is loaded from the event, the caller needs the permission to publish it, and
/// the content manager restores it. An item that still exists is left to <c>restoreContentItemVersion</c>.
/// </summary>
public sealed class RestoreDeletedContentItemTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "restoreDeletedContentItem";

    // The property of an audit trail event that keeps the content item, named after the Contents module's model.
    private const string ContentEventData = "AuditTrailContentEvent";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "eventId": { "type": "string", "description": "The id of the audit trail event that kept the item, such as its Removed event, from listAuditTrailEvents." }
      },
      "required": ["eventId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Brings a deleted content item back from the version an audit trail event kept, such as its Removed event. Needs the permission to publish the item.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        // The event is read from the audit trail, which needs the permission to view it.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AuditTrailPermissions.ViewAuditTrail))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("eventId", out var eventId) || string.IsNullOrWhiteSpace(eventId))
        {
            return "Nothing was restored: give the eventId. Use listAuditTrailEvents to find the item's Removed event.";
        }

        var auditTrailEvent = await services.GetRequiredService<IAuditTrailManager>().GetEventAsync(eventId.Trim());

        if (auditTrailEvent?.Properties?[ContentEventData]?["ContentItem"] is not JsonObject kept)
        {
            return $"Nothing was restored: the audit trail event '{eventId.Trim()}' does not keep a content item. Use listAuditTrailEvents to find the item's Removed event.";
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var contentItem = JNode.ToObject<ContentItem>(kept);

        if (await contentManager.GetAsync(contentItem.ContentItemId, VersionOptions.Latest) is not null)
        {
            return $"Nothing was restored: '{contentItem.DisplayText}' was not deleted. To bring back an earlier version, use restoreContentItemVersion.";
        }

        contentItem = await contentManager.LoadAsync(contentItem);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, CommonPermissions.PublishContent, contentItem))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var result = await contentManager.RestoreAsync(contentItem);

        if (!result.Succeeded)
        {
            var errors = result.Errors.Select(error => error.ErrorMessage).Where(message => !string.IsNullOrEmpty(message)).ToArray();

            return $"Nothing was restored: the version is not valid{(errors.Length == 0 ? "." : $": {string.Join(" ", errors)}")}";
        }

        return AgentToolResults.Json(new
        {
            restored = true,
            contentItemId = contentItem.ContentItemId,
            contentType = contentItem.ContentType,
            title = contentItem.DisplayText,
            published = contentItem.Published,
        });
    }
}
