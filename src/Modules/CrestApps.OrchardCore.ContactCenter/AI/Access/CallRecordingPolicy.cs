using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks what the Call recordings page checks: the caller may hear everyone's recordings, or only those of the calls
/// they took. Erasing a recording also needs the permission to delete recordings.
/// </summary>
internal sealed class CallRecordingPolicy : AIToolPermissionPolicy
{
    private readonly CallRecordingAccessEvaluator _accessEvaluator;
    private readonly ICallRecordingStore _recordingStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallRecordingPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accessEvaluator">The service that tells which recordings a user may hear.</param>
    /// <param name="recordingStore">The store of the recordings.</param>
    public CallRecordingPolicy(
        IAuthorizationService authorizationService,
        CallRecordingAccessEvaluator accessEvaluator,
        ICallRecordingStore recordingStore)
        : base(authorizationService)
    {
        _accessEvaluator = accessEvaluator;
        _recordingStore = recordingStore;
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.ListenToOwnCallRecordings;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var access = await _accessEvaluator.GetAccessAsync(context.User);

        if (!access.CanListOwn || string.IsNullOrEmpty(access.UserId))
        {
            return AIToolAccessDecision.Refuse();
        }

        var arguments = new ContactCenterToolArguments(context.Arguments);

        if (context.ToolName == ListCallRecordingsTool.TheName)
        {
            // The list holds every agent's calls unless the call names one agent, so someone who may hear only their own
            // calls has to name themselves.
            return access.CanListEveryone || string.Equals(arguments.GetString("agentUserId"), access.UserId, StringComparison.Ordinal)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse($"The current user may list only the calls they took. Call this again with agentUserId set to '{access.UserId}'.");
        }

        if (context.ToolName == EraseCallRecordingTool.TheName &&
            !await AuthorizationService.AuthorizeAsync(context.User, ContactCenterPermissions.DeleteCallRecordings))
        {
            return AIToolAccessDecision.Refuse("The current user may not erase call recordings.");
        }

        var id = arguments.GetString("id");

        if (id is null)
        {
            return AIToolAccessDecision.Refuse("The id argument is required.");
        }

        var recording = await _recordingStore.FindByIdAsync(id, cancellationToken);

        return CallRecordingAccess.IsPlayable(recording) && access.CanHear(recording)
            ? AIToolAccessDecision.Allow(recording)
            : AIToolAccessDecision.Refuse($"The current user may hear no recording with the ID '{id}'. Use listCallRecordings to find the right one.");
    }
}
