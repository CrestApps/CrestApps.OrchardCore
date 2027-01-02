using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Agreements.Invoicing.AI.Access;

/// <summary>
/// Checks what billing agreements needs, as the button of an agreement's page does: the permissions to manage agreements
/// and to issue invoices, and those to see what is billed, which has to be shown first.
/// </summary>
internal sealed class BillAgreementsPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BillAgreementsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public BillAgreementsPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => AgreementsPermissions.ManageAgreements;

    /// <summary>
    /// Determines whether a user may pick the tool: they hold all of them.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) &&
            await AuthorizationService.AuthorizeAsync(user, InvoicingPermissions.IssueInvoices) &&

            // Nobody else can see the preview it needs.
            await AuthorizationService.AuthorizeAsync(user, AgreementsPermissions.ViewAgreementFinancials) &&
            await AuthorizationService.AuthorizeAsync(user, InvoicingPermissions.ViewInvoices);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Billing agreements needs the permissions to manage agreements, to see their financials, and to view and issue invoices.");
    }
}
