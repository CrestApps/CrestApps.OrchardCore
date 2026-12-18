using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ChatSessions.Access;

/// <summary>
/// Checks what the chat History page of a profile asks for to delete a conversation: the permission to delete
/// conversations, and the one to chat with the profile of the conversation.
/// </summary>
internal sealed class DeleteAIConversationPolicy : AIToolPermissionPolicy
{
    private readonly IAIChatSessionManager _sessionManager;
    private readonly IAIProfileManager _profileManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteAIConversationPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="sessionManager">The chat sessions.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    public DeleteAIConversationPolicy(
        IAuthorizationService authorizationService,
        IAIChatSessionManager sessionManager,
        IAIProfileManager profileManager)
        : base(authorizationService)
    {
        _sessionManager = sessionManager;
        _profileManager = profileManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => AIPermissions.DeleteChatSession;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        // The tool answers a call without a session, or with one that does not exist, and deletes nothing.
        if (!context.Arguments.TryGetFirstString("sessionId", out var sessionId) || string.IsNullOrWhiteSpace(sessionId) ||
            await _sessionManager.FindByIdAsync(sessionId.Trim(), cancellationToken) is not { } session ||
            string.IsNullOrEmpty(session.ProfileId) ||
            await _profileManager.FindByIdAsync(session.ProfileId, cancellationToken) is not { } profile)
        {
            return AIToolAccessDecision.Allow();
        }

        return await AuthorizationService.AuthorizeAsync(context.User, AIPermissions.QueryAnyAIProfile, profile)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user may no longer chat with the profile of this conversation, so they may not delete it here.");
    }
}
