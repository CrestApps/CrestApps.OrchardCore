using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks what the Shared voicemail page checks: the voicemail is of a queue the caller is entitled to, nobody else is
/// handling it, and deleting it or taking it over needs the permission to manage shared voicemail.
/// </summary>
internal sealed class SharedVoicemailPolicy : AIToolPermissionPolicy
{
    private readonly ISharedVoicemailAuthorizationService _voicemailAuthorizationService;
    private readonly ISharedVoicemailManager _voicemailManager;
    private readonly IActivityQueueManager _queueManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SharedVoicemailPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="voicemailAuthorizationService">The service that tells which voicemail boxes a user may use.</param>
    /// <param name="voicemailManager">The shared voicemail manager.</param>
    /// <param name="queueManager">The queue manager.</param>
    public SharedVoicemailPolicy(
        IAuthorizationService authorizationService,
        ISharedVoicemailAuthorizationService voicemailAuthorizationService,
        ISharedVoicemailManager voicemailManager,
        IActivityQueueManager queueManager)
        : base(authorizationService)
    {
        _voicemailAuthorizationService = voicemailAuthorizationService;
        _voicemailManager = voicemailManager;
        _queueManager = queueManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.AccessSharedVoicemail;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var access = await _voicemailAuthorizationService.GetAccessAsync(context.User, cancellationToken);

        if (!access.CanAccess)
        {
            return AIToolAccessDecision.Refuse();
        }

        var arguments = new ContactCenterToolArguments(context.Arguments);

        if (context.ToolName == ListSharedVoicemailsTool.TheName)
        {
            return await AuthorizeListAsync(access, arguments.GetString("queue"), cancellationToken);
        }

        var id = arguments.GetString("id");

        if (id is null)
        {
            return AIToolAccessDecision.Refuse("The id argument is required.");
        }

        var voicemail = await _voicemailManager.FindByIdAsync(id, cancellationToken);

        return access.CoversQueue(voicemail?.QueueId) && MayAct(context.ToolName, arguments.GetString("action"), access, voicemail)
            ? AIToolAccessDecision.Allow(voicemail)
            : AIToolAccessDecision.Refuse($"The current user may not do this with a voicemail with the ID '{id}'. Somebody else may be handling it, or it is not in one of the user's queues. Use listSharedVoicemails to find the right one.");
    }

    // A voicemail that is already done, or that nobody has claimed, is let through for the action that does nothing to it
    // then: the tool says so itself.
    private static bool MayAct(string toolName, string action, SharedVoicemailAccess access, SharedVoicemail voicemail)
    {
        if (toolName == DeleteSharedVoicemailTool.TheName)
        {
            return access.CanDelete(voicemail);
        }

        return toolName == UpdateSharedVoicemailTool.TheName && string.Equals(action, "release", StringComparison.OrdinalIgnoreCase)
            ? voicemail.Status == SharedVoicemailStatus.New || access.CanRelease(voicemail)
            : voicemail.Status == SharedVoicemailStatus.Resolved || access.CanWork(voicemail);
    }

    // The list holds the voicemails of every queue unless the call names one, so someone who may not use every box has to
    // name one of their own queues.
    private async Task<AIToolAccessDecision> AuthorizeListAsync(SharedVoicemailAccess access, string queueText, CancellationToken cancellationToken)
    {
        if (access.AllQueues)
        {
            return AIToolAccessDecision.Allow();
        }

        var queues = (await _queueManager.GetAllAsync(cancellationToken))
            .Where(queue => queue is not null)
            .ToList();
        var named = queues
            .Where(queue => string.Equals(queue.ItemId, queueText, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(queue.Name, queueText, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (queueText is not null && named.Count == 1 && access.CoversQueue(named[0].ItemId))
        {
            return AIToolAccessDecision.Allow();
        }

        var own = queues
            .Where(queue => access.CoversQueue(queue.ItemId))
            .Select(queue => $"{queue.Name} ({queue.ItemId})")
            .ToList();

        return AIToolAccessDecision.Refuse(own.Count == 0
            ? "The current user is not entitled to the shared voicemail of any queue."
            : $"The current user may list the voicemails of one of their own queues at a time. Call this again with queue set to the ID of one of these: {string.Join(", ", own)}.");
    }
}
