using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.AI.Access;

/// <summary>
/// Checks which conversations a user's inbox shows: every one with the permission to view all of them, otherwise the
/// user's own and the unassigned ones of the queues they serve. The call asks for those with its scope and queue.
/// </summary>
internal sealed class ListMessagingConversationsPolicy : AIToolPermissionPolicy
{
    private readonly IAgentProfileManager _agentProfileManager;
    private readonly IAgentEntitlementPolicy _entitlementPolicy;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListMessagingConversationsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="agentProfileManager">The manager of the agent profiles.</param>
    /// <param name="entitlementPolicy">The policy that decides which queues an agent may serve.</param>
    public ListMessagingConversationsPolicy(
        IAuthorizationService authorizationService,
        IAgentProfileManager agentProfileManager,
        IAgentEntitlementPolicy entitlementPolicy)
        : base(authorizationService)
    {
        _agentProfileManager = agentProfileManager;
        _entitlementPolicy = entitlementPolicy;
    }

    /// <inheritdoc/>
    public override Permission Permission => MessagingPermissions.UseMessagingWorkspace;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var agent = string.IsNullOrEmpty(userId)
            ? null
            : await _agentProfileManager.FindByUserIdAsync(userId, cancellationToken);
        var inbox = await MessagingInboxScope.ResolveAsync(AuthorizationService, _entitlementPolicy, context.User, agent);

        if (inbox.IncludeAll)
        {
            return AIToolAccessDecision.Allow();
        }

        if (inbox.AgentId is null)
        {
            return AIToolAccessDecision.Refuse("The current user has no conversations of their own, because they have no agent profile yet, and may not view every conversation.");
        }

        var isAllowed = Read(context, "scope")?.ToLowerInvariant() switch
        {
            "mine" => true,
            "unassigned" => Read(context, "queueId") is { } queueId && inbox.QueueIds.Contains(queueId, StringComparer.OrdinalIgnoreCase),
            _ => false,
        };

        return isAllowed
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user may list only their own conversations, with the scope mine" +
                (inbox.QueueIds.Count == 0
                    ? "."
                    : $", and the unassigned ones of one of their queues, with the scope unassigned and queueId set to one of these: {string.Join(", ", inbox.QueueIds)}."));
    }

    private static string Read(AIToolAccessContext context, string argument)
    {
        return context.Arguments.TryGetFirstString(argument, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;
    }
}
