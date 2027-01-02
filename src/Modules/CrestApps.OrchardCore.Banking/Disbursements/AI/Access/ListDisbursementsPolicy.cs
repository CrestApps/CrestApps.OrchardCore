using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.Disbursements.AI.Access;

/// <summary>
/// The rule of the tool that lists disbursements: the caller may view disbursements, and sees those of the sources they may
/// see, such as the pay of one employer, as their admin list does.
/// </summary>
internal sealed class ListDisbursementsPolicy : AIToolPermissionPolicy
{
    private readonly ISourceAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListDisbursementsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="access">The service that knows whose payments a user may see.</param>
    public ListDisbursementsPolicy(
        IAuthorizationService authorizationService,
        ISourceAccessService access)
        : base(authorizationService)
    {
        _access = access;
    }

    /// <inheritdoc/>
    public override Permission Permission => DisbursementsPermissions.ViewDisbursements;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await AuthorizationService.AuthorizeAsync(context.User, Permission)
            ? AIToolAccessDecision.Allow(await _access.GetFilterAsync(context.User, SourceAccessLevel.View, cancellationToken))
            : AIToolAccessDecision.Refuse($"It needs the '{Permission.Name}' permission, which the current user does not have.");
    }
}
