using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;

/// <summary>
/// The plain rules <see cref="MessagingConversationService"/> applies to a conversation and its messages.
/// </summary>
internal static class MessagingConversationRules
{
    // A reply claims the thread only when nobody holds it: no agent is assigned, and a personal thread has no
    // other owner. Taking it from whoever holds it is a transfer, a separate action the holder or a supervisor takes.
    internal static bool IsClaimableBy(MessagingConversation conversation, string agentId)
    {
        if (string.IsNullOrEmpty(agentId))
        {
            return false;
        }

        if (conversation.AssignmentStatus == ConversationAssignmentStatus.Assigned && !string.IsNullOrEmpty(conversation.AssignedAgentId))
        {
            return false;
        }

        return conversation.OwnerType != ConversationOwnerType.Personal ||
            string.IsNullOrEmpty(conversation.OwnerId) ||
            string.Equals(conversation.OwnerId, agentId, StringComparison.OrdinalIgnoreCase);
    }

    // Bulk mail: a broadcast, or automation reaching out before the contact wrote.
    internal static bool IsBulk(MessagingOutboundPurpose purpose)
    {
        return purpose is MessagingOutboundPurpose.Broadcast or MessagingOutboundPurpose.Outreach;
    }

    // Refused for good: a retry could not succeed, so the message was not queued for one.
    internal static bool IsRefused(OmnichannelMessage message)
    {
        return string.Equals(message.DeliveryStatus, MessageDeliveryStatus.Failed.ToString(), StringComparison.Ordinal);
    }
}
