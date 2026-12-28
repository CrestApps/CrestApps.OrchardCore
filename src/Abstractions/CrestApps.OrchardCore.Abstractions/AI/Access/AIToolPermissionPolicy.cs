using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Access;

/// <summary>
/// The base of an <see cref="IAIToolAccessPolicy"/> that checks an Orchard Core permission. It names the permission, so
/// CrestApps.Core's access gate offers the tool to every caller who holds it without a record (people and AI service
/// identities alike), and the editors can tell who may pick the tool without a call to check.
/// </summary>
/// <remarks>
/// Derive from <see cref="AIToolRecordPolicy{TRecord}"/> when the permission is checked on one record. A visitor is
/// refused before the policy runs unless <see cref="AIToolPermissionPolicyBase.DecidesForVisitors"/> is overridden.
/// </remarks>
public abstract class AIToolPermissionPolicy : AIToolPermissionPolicyBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolPermissionPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    protected AIToolPermissionPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <summary>
    /// Gets the permission the caller needs.
    /// </summary>
    public abstract Permission Permission { get; }

    /// <summary>
    /// Gets the requirement of <see cref="Permission"/>.
    /// </summary>
    public override IAuthorizationRequirement Requirement => new PermissionRequirement(Permission);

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
    /// Determines whether the gate may offer the tool to the caller: <see cref="CanOfferAsync(ClaimsPrincipal)"/> for the
    /// caller's principal.
    /// </summary>
    /// <param name="context">The tool and the caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the tool may be offered.</returns>
    public sealed override async ValueTask<bool> CanOfferAsync(AIToolOfferContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User);
    }
}
