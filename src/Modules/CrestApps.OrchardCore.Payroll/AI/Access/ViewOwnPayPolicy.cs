using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// Checks the permission to view one's own pay, as the pages of My pay do. The tool reads nobody else's.
/// </summary>
internal sealed class ViewOwnPayPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewOwnPayPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ViewOwnPayPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => PayrollPermissions.ViewOwnPay;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await AuthorizationService.AuthorizeAsync(context.User, Permission)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"It needs the '{Permission.Name}' permission, which the current user does not have.");
    }
}
