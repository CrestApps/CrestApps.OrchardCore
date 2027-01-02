using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.AI;

/// <summary>
/// Says to whom a message would be sent, read from the conversation. The text is among the arguments on the card.
/// </summary>
internal sealed class MessagingCallDescriber : IAIToolCallDescriber
{
    private readonly IMessagingConversationStore _conversations;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessagingCallDescriber"/> class.
    /// </summary>
    /// <param name="conversations">Finds the conversation.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MessagingCallDescriber(
        IMessagingConversationStore conversations,
        IStringLocalizer<MessagingCallDescriber> stringLocalizer)
    {
        _conversations = conversations;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = AIModuleTools.ReadString(arguments, "conversationId");
        var to = AIModuleTools.ReadString(arguments, "to");

        if ((id is null) == (to is null))
        {
            return null;
        }

        if (to is not null)
        {
            return S["Send a message to {0}. It can't be taken back.", to];
        }

        return await _conversations.FindByIdAsync(id, cancellationToken) is { } conversation
            ? S["Send a message to {0} in their conversation. It can't be taken back.", conversation.ContactAddress]
            : S["This will be refused: no conversation has the id '{0}'.", id];
    }
}
