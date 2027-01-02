using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Finds the live AI call a tool names and checks what the live dashboard checks: the permission to monitor the contact
/// center, and that the call is in the supervisor's scope (<see cref="SupervisorAICallScope"/>).
/// </summary>
internal class LiveAIVoiceCallPolicy : AIToolRecordPolicy<LiveCallTarget>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LiveAIVoiceCallPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public LiveAIVoiceCallPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.MonitorContactCenter;

    /// <inheritdoc/>
    protected sealed override async ValueTask<LiveCallTarget> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return (await LiveCallTargets.FindAICallAsync(context.Services, GetActivityId(context), cancellationToken)).Target;
    }

    /// <inheritdoc/>
    protected sealed override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, LiveCallTarget record)
    {
        return await CanOfferAsync(context.User) &&
            context.Services.GetService<ISupervisorQueueAuthorizationService>() is { } queueAuthorization &&
            await SupervisorAICallScope.IsAuthorizedAsync(record.Activity, AuthorizationService, queueAuthorization, context.User, CancellationToken.None);
    }

    /// <inheritdoc/>
    protected sealed override string GetRefusal(AIToolAccessContext context)
    {
        return $"No live AI call the current user supervises has the id '{GetActivityId(context)}'. Use listLiveAIVoiceCalls to find it.";
    }

    private static string GetActivityId(AIToolAccessContext context)
    {
        return new ContactCenterToolArguments(context.Arguments).GetString("activityId");
    }
}
