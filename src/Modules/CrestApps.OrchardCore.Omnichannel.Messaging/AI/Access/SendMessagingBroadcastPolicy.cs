using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.AI.Access;

/// <summary>
/// Checks what a broadcast needs, as the Broadcasts page does: the permission to send group messages, and no recipient
/// who already has a conversation the caller may not send on, because a colleague or another queue handles it.
/// </summary>
internal sealed class SendMessagingBroadcastPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SendMessagingBroadcastPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public SendMessagingBroadcastPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => MessagingPermissions.SendGroupMessages;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        // The tool says itself why it can't queue a call it refuses for another reason.
        var (check, _) = await SendMessagingBroadcastTool.CheckRecipientsAsync(context.Services, context.User, context.Arguments, cancellationToken);

        return check is null || check.UnreachableRecipients.Count == 0
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"Nothing was queued: these recipients already have a conversation the current user may not send on, handled by a colleague or another queue: {string.Join(", ", check.UnreachableRecipients)}. Leave them out.");
    }
}
