using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks what a note into a live AI call needs: the permission to intervene in calls and the one to monitor the
/// contact center.
/// </summary>
internal sealed class SendNoteToLiveAIVoiceCallPolicy : AllPermissionsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SendNoteToLiveAIVoiceCallPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public SendNoteToLiveAIVoiceCallPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.InterveneInCalls;

    /// <inheritdoc/>
    protected override IEnumerable<Permission> OtherPermissions => [ContactCenterPermissions.MonitorContactCenter];
}
