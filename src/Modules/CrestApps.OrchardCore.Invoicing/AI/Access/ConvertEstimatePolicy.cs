using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Invoicing.AI.Access;

/// <summary>
/// Checks what invoicing an estimate needs, as the estimate's page does: the permission to manage estimates and the one
/// to create invoices.
/// </summary>
internal sealed class ConvertEstimatePolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConvertEstimatePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ConvertEstimatePolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => InvoicingPermissions.ManageEstimates;

    /// <summary>
    /// Determines whether a user may pick the tool: they hold both permissions.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) &&
            await AuthorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageInvoices);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Invoicing an estimate needs the permission to manage estimates and the one to create invoices.");
    }
}
