using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Access;

/// <summary>
/// The base of an <see cref="IAIToolAccessPolicy"/> that checks an Orchard Core permission. It names the permission, so
/// the lists that offer tools (on a profile, a chat interaction, the MCP server) can tell who may pick the tool without a
/// call to check.
/// </summary>
/// <remarks>
/// Derive from <see cref="AIToolRecordPolicy{TRecord}"/> when the permission is checked on one record.
/// </remarks>
public abstract class AIToolPermissionPolicy : IAIToolAccessPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolPermissionPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    protected AIToolPermissionPolicy(IAuthorizationService authorizationService)
    {
        AuthorizationService = authorizationService;
    }

    /// <summary>
    /// Gets the permission the caller needs.
    /// </summary>
    public abstract Permission Permission { get; }

    /// <summary>
    /// Gets the authorization service.
    /// </summary>
    protected IAuthorizationService AuthorizationService { get; }

    /// <summary>
    /// Determines whether a user may pick the tool, before there is a call. The default asks for <see cref="Permission"/>
    /// without a record. Override it when holding the permission on some records is enough.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public virtual Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, Permission);
    }

    /// <summary>
    /// Decides whether the call may run.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The decision.</returns>
    public abstract ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default);
}
