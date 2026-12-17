using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Access;

/// <summary>
/// The base of a policy for a tool whose admin page asks for more than one permission. The caller needs all of them.
/// </summary>
internal abstract class AllPermissionsPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AllPermissionsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    protected AllPermissionsPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <summary>
    /// Gets the permissions the caller needs besides <see cref="AIToolPermissionPolicy.Permission"/>.
    /// </summary>
    protected abstract IEnumerable<Permission> OtherPermissions { get; }

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (!await AuthorizationService.AuthorizeAsync(user, Permission))
        {
            return false;
        }

        foreach (var permission in OtherPermissions)
        {
            if (!await AuthorizationService.AuthorizeAsync(user, permission))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse();
    }
}
