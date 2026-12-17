using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Profiles.Access;

/// <summary>
/// Checks the permission to chat with the AI profile a call names. It can be granted for one profile.
/// </summary>
internal sealed class QueryAIProfilePolicy : AIToolRecordPolicy<AIProfile>
{
    private readonly IAIProfileManager _profileManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="QueryAIProfilePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    public QueryAIProfilePolicy(
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager)
        : base(authorizationService)
    {
        _profileManager = profileManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => AIPermissions.QueryAnyAIProfile;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (await AuthorizationService.AuthorizeAsync(user, Permission))
        {
            return true;
        }

        foreach (var profile in await _profileManager.GetAllAsync())
        {
            if (await AuthorizationService.AuthorizeAsync(user, Permission, profile))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    protected override async ValueTask<AIProfile> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.Arguments.TryGetFirstString("profileId", out var profileId)
            ? await _profileManager.FindByIdAsync(profileId.Trim(), cancellationToken)
            : null;
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("profileId", out var profileId)
            ? $"The current user may chat with no AI profile with the ID '{profileId}'."
            : "The profileId argument is required.";
    }
}
