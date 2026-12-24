using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.AI;

/// <summary>
/// Finds the conversation a messaging tool works on, by its ID or by the customer's address on a channel as the
/// workspace's "message this customer" link does.
/// </summary>
internal static class MessagingConversationLookup
{
    /// <summary>
    /// The schema properties that name a conversation.
    /// </summary>
    public const string SchemaProperties =
    """
        "conversationId": {
          "type": "string",
          "description": "The ID of the conversation. Call listMessagingConversations to find it."
        },
        "channel": {
          "type": "string",
          "description": "With contactAddress, instead of conversationId: the channel of the conversation, such as SMS."
        },
        "contactAddress": {
          "type": "string",
          "description": "With channel, instead of conversationId: the customer's address, such as +15550107788."
        }
    """;

    /// <summary>
    /// Finds the conversation.
    /// </summary>
    /// <returns>The conversation, or the sentence that says why there is none.</returns>
    public static async Task<(MessagingConversation Conversation, string Refusal)> FindAsync(
        AIFunctionArguments arguments,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var store = services.GetRequiredService<IMessagingConversationStore>();
        var id = Read(arguments, "conversationId");
        MessagingConversation conversation;

        if (id is not null)
        {
            conversation = await store.FindByIdAsync(id, cancellationToken);
        }
        else
        {
            var channelName = Read(arguments, "channel");
            var address = Read(arguments, "contactAddress");

            if (channelName is null || address is null)
            {
                return (null, "Give the conversationId, or the channel and the contactAddress of the customer.");
            }

            var channel = services.GetRequiredService<IMessagingChannelResolver>().Get(channelName);

            if (channel is null)
            {
                return (null, $"No messaging channel named '{channelName}' is enabled.");
            }

            var normalized = channel.NormalizeAddress(address);

            conversation = string.IsNullOrEmpty(normalized)
                ? null
                : await store.FindByContactAsync(channel.Name, normalized, cancellationToken);
        }

        if (conversation is null)
        {
            return (null, "No conversation matches. Call listMessagingConversations to find it.");
        }

        return (conversation, null);
    }

    private static string Read(AIFunctionArguments arguments, string key)
        => arguments.TryGetFirstString(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}
