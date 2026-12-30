using System.Security.Claims;
using CrestApps.OrchardCore.ContactCenter.Core;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks what a note into a live AI call needs: everything reading the call needs (<see cref="LiveAIVoiceCallPolicy"/>)
/// and the permission to intervene in calls.
/// </summary>
internal sealed class SendNoteToLiveAIVoiceCallPolicy : LiveAIVoiceCallPolicy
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
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await base.CanOfferAsync(user) &&
            await AuthorizationService.AuthorizeAsync(user, ContactCenterPermissions.InterveneInCalls);
    }
}
