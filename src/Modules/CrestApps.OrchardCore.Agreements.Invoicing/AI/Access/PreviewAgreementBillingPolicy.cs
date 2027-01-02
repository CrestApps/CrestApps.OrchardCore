using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Agreements.Invoicing.AI.Access;

/// <summary>
/// Checks what seeing the billing of agreements needs, as the billing card of an agreement does: the permissions to view
/// agreements, their prices, and invoices.
/// </summary>
internal sealed class PreviewAgreementBillingPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PreviewAgreementBillingPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public PreviewAgreementBillingPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => AgreementsPermissions.ViewAgreements;

    /// <summary>
    /// Determines whether a user may pick the tool: they hold all three permissions.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) &&
            await AuthorizationService.AuthorizeAsync(user, AgreementsPermissions.ViewAgreementFinancials) &&
            await AuthorizationService.AuthorizeAsync(user, InvoicingPermissions.ViewInvoices);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Seeing what agreements are billed needs the permissions to view agreements, their financials and invoices.");
    }
}
