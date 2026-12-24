using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.AI;

/// <summary>
/// Changes a conversation's handling state with the services of the workspace's claim, status, read and favorite
/// actions. Claiming and favorites work on the signed-in user's own agent profile.
/// </summary>
internal sealed class UpdateMessagingConversationTool : MessagingAIToolBase
{
    /// <summary>
    /// The answer to a claim when nobody is signed in to the chat, so there is nobody to assign the conversation to.
    /// </summary>
    public const string NoSignedInUserClaimMessage = "Nothing was changed: claiming assigns the conversation to the signed-in user, and nobody is signed in to this chat.";

    /// <summary>
    /// The answer to a favorite change when nobody is signed in to the chat, so there are no favorites of theirs to keep.
    /// </summary>
    public const string NoSignedInUserFavoriteMessage = "Nothing was changed: favorites are the signed-in user's own, and nobody is signed in to this chat.";

    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateMessagingConversation";

    private static readonly JsonElement _jsonSchema = Schema(
    $$"""
    {
      "type": "object",
      "properties": {
        {{MessagingConversationLookup.SchemaProperties}},
        "action": {
          "type": "string",
          "enum": ["claim", "open", "snooze", "close", "markRead", "favorite", "unfavorite"],
          "description": "claim takes the conversation; open, snooze and close set its status; markRead marks it read for everyone; favorite and unfavorite star or unstar the customer for the caller."
        }
      },
      "required": ["action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes a conversation's handling state: claim it, set status open/snoozed/closed, mark it read, or set/clear it as a favorite.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var action = ReadString(arguments, "action")?.ToLowerInvariant();
        ConversationStatus? status = action switch
        {
            "open" => ConversationStatus.Open,
            "snooze" => ConversationStatus.Snoozed,
            "close" => ConversationStatus.Closed,
            _ => null,
        };

        if (status is null && action is not ("claim" or "markread" or "favorite" or "unfavorite"))
        {
            return "Nothing was changed: action must be claim, open, snooze, close, markRead, favorite or unfavorite.";
        }

        var (conversation, refusal) = await MessagingConversationLookup.FindAsync(arguments, services, cancellationToken);

        if (refusal is not null)
        {
            return "Nothing was changed: " + refusal;
        }

        var conversationService = services.GetRequiredService<IMessagingConversationService>();

        switch (action)
        {
            case "claim":
            {
                if (user is null)
                {
                    return NoSignedInUserClaimMessage;
                }

                var agent = await GetCurrentAgentAsync(services, user);

                if (agent is null)
                {
                    return "Nothing was changed: you must have an agent profile to claim conversations.";
                }

                var result = await conversationService.ClaimAsync(conversation.ItemId, agent.ItemId, cancellationToken: cancellationToken);

                return result.Succeeded
                    ? Done(conversation.ItemId, "claimed")
                    : $"The conversation could not be claimed: {result.Error}";
            }

            case "markread":
                if (MessagingConversationReadState.MarkRead(conversation))
                {
                    if (user is null)
                    {
                        await services.GetRequiredService<IMessagingConversationStore>().UpdateAsync(conversation, cancellationToken);
                    }
                    else
                    {
                        await services.GetRequiredService<MessagingWorkspaceBuilder>().SaveReadAsync(user, conversation);
                    }
                }

                return Done(conversation.ItemId, "marked read");

            case "favorite":
            case "unfavorite":
            {
                if (user is null)
                {
                    return NoSignedInUserFavoriteMessage;
                }

                var agent = await GetCurrentAgentAsync(services, user);

                if (agent is null)
                {
                    return "Nothing was changed: you must have an agent profile to keep favorites.";
                }

                var favorite = action == "favorite";

                await services.GetRequiredService<IMessagingFavoritesService>()
                    .SetFavoriteAsync(agent, conversation, conversation.ContactAddress, favorite, cancellationToken);

                return Done(conversation.ItemId, favorite ? "starred" : "unstarred");
            }

            default:
            {
                var result = await conversationService.SetStatusAsync(conversation.ItemId, status.Value, cancellationToken: cancellationToken);

                return result.Succeeded
                    ? Done(conversation.ItemId, $"set to {status.Value}")
                    : $"The conversation could not be updated: {result.Error}";
            }
        }
    }

    private static string Done(string conversationId, string change)
        => Json(new
        {
            conversationId,
            change,
        });
}
