using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Invoicing.AI.Access;

/// <summary>
/// Checks what the buttons of a draft invoice's page need: issuing needs the permission to issue invoices, e-mailing the
/// issued invoice the one to create invoices too, and submitting a draft for approval either of them.
/// </summary>
internal sealed class IssueInvoicePolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IssueInvoicePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public IssueInvoicePolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => InvoicingPermissions.IssueInvoices;

    /// <summary>
    /// Determines whether a user may pick the tool: they may issue invoices, or create them and so submit them for approval.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageInvoices);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The tool submits the draft and sends nothing when the call asks for both.
        if (InvoiceAIToolBase.ReadBool(context.Arguments, "submitForApproval") == true)
        {
            return await CanOfferAsync(context.User)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse("Submitting an invoice for approval needs the permission to create invoices or the one to issue them.");
        }

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse("Issuing an invoice needs the permission to issue invoices.");
        }

        return InvoiceAIToolBase.ReadBool(context.Arguments, "send") != true || await AuthorizationService.AuthorizeAsync(context.User, InvoicingPermissions.ManageInvoices)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("E-mailing the issued invoice needs the permission to create invoices too. Leave send out to issue it without e-mailing it.");
    }
}
