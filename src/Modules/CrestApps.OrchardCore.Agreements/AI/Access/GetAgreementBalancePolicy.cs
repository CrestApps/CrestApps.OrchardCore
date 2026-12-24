using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Agreements.AI.Access;

/// <summary>
/// Checks what the balance of an agreement needs: the permission to view agreements, and the permission to view the
/// account the answer names.
/// </summary>
internal sealed class GetAgreementBalancePolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetAgreementBalancePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public GetAgreementBalancePolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => AgreementsPermissions.ViewAgreements;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        // Without an account, the answer names none.
        var account = await GetAgreementBalanceTool.FindAccountAsync(context.Services, context.Arguments, cancellationToken);

        return account is null || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.ViewContent, account)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user may not see the account of this agreement, so they may not see its balance either.");
    }
}
