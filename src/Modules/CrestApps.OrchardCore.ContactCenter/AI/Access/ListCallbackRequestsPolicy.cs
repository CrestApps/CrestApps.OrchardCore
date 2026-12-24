using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks who may list callback requests: everyone's with the permission to view the reports, which supervisors have too,
/// and an agent only their own, which a call asks for by naming that agent.
/// </summary>
internal sealed class ListCallbackRequestsPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListCallbackRequestsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ListCallbackRequestsPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.ViewReports;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, ContactCenterPermissions.SignIntoQueues);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Allow();
        }

        var userId = ContactCenterOperationsSupport.GetUserId(context.User);

        if (userId is null || !await AuthorizationService.AuthorizeAsync(context.User, ContactCenterPermissions.SignIntoQueues))
        {
            return AIToolAccessDecision.Refuse();
        }

        // The tool takes the user ID of an agent too, and then lists that agent's callbacks only.
        return string.Equals(new ContactCenterToolArguments(context.Arguments).GetString("agentId"), userId, StringComparison.Ordinal)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may list only their own callbacks. Call this again with agentId set to '{userId}'.");
    }
}
