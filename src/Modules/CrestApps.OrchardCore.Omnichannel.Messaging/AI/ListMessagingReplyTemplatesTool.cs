using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.AI;

/// <summary>
/// Lists the reply templates the workspace's composer offers, with their placeholders filled in for a conversation's
/// contact when one is named, as the composer fills them. The text is only offered: nothing is sent.
/// </summary>
internal sealed class ListMessagingReplyTemplatesTool : MessagingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMessagingReplyTemplates";

    private static readonly JsonElement _jsonSchema = Schema(
    $$"""
    {
      "type": "object",
      "properties": {
        {{MessagingConversationLookup.SchemaProperties}},
        "search": {
          "type": "string",
          "description": "Only templates whose name or text contains these words."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the messaging workspace's reply templates with their text, filled in for a conversation's contact when one is named, as the composer offers them. Nothing is sent; send the chosen text with sendMessagingMessage.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        string contactName = null;

        if (ReadString(arguments, "conversationId") is not null || ReadString(arguments, "contactAddress") is not null)
        {
            var (conversation, refusal) = await MessagingConversationLookup.FindAsync(arguments, services, user, ConversationOperation.View, cancellationToken);

            if (refusal is not null)
            {
                return refusal;
            }

            // The composer fills the templates with the name of the conversation's contact.
            contactName = string.IsNullOrEmpty(conversation.ContactContentItemId)
                ? null
                : (await services.GetRequiredService<IContentManager>().GetAsync(conversation.ContactContentItemId, VersionOptions.Latest))?.DisplayText;
        }

        var search = ReadString(arguments, "search");
        var templates = await services.GetRequiredService<MessagingWorkspaceBuilder>().GetTemplatesAsync(contactName, cancellationToken);

        var items = templates
            .Where(template => search is null ||
                (template.Name?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (template.Body?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
            .Select(template => new
            {
                id = template.ItemId,
                name = template.Name,
                text = template.Body,
            })
            .ToList();

        return Json(new
        {
            items,
            total = items.Count,
            note = items.Count == 0
                ? "The workspace has no reply templates" + (search is null ? "." : " that match.")
                : "The texts are only offered. Send one, as it is or changed, with sendMessagingMessage.",
        });
    }
}
