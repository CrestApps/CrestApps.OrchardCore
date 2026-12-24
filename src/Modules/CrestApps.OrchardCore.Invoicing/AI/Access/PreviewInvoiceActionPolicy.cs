using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Invoicing.AI.Access;

/// <summary>
/// Checks the permission of the action a call previews: the one to void invoices for a void or a write-off, and the one
/// to record payments for a payment.
/// </summary>
internal sealed class PreviewInvoiceActionPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PreviewInvoiceActionPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public PreviewInvoiceActionPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => InvoicingPermissions.VoidInvoices;

    /// <summary>
    /// Determines whether a user may pick the tool: they may void invoices or record payments.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, InvoicingPermissions.RecordInvoicePayments);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        switch (InvoiceActionToolBase.ReadAction(context.Arguments))
        {
            case InvoiceActionToolBase.VoidAction or InvoiceActionToolBase.WriteOffAction:
                return await AuthorizationService.AuthorizeAsync(context.User, Permission)
                    ? AIToolAccessDecision.Allow()
                    : AIToolAccessDecision.Refuse("Voiding or writing off an invoice needs the permission to void invoices.");

            case InvoiceActionToolBase.RecordPaymentAction:
                return await AuthorizationService.AuthorizeAsync(context.User, InvoicingPermissions.RecordInvoicePayments)
                    ? AIToolAccessDecision.Allow()
                    : AIToolAccessDecision.Refuse("Recording a payment needs the permission to record invoice payments.");

            default:
                return AIToolAccessDecision.Refuse($"The action must be {InvoiceActionToolBase.VoidAction}, {InvoiceActionToolBase.WriteOffAction} or {InvoiceActionToolBase.RecordPaymentAction}.");
        }
    }
}
