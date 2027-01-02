using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Core;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// The customers whose billable work a member of staff may review: every customer with
/// <see cref="InvoicingPermissions.ReviewBilling"/>, else the accounts they look after with
/// <see cref="InvoicingPermissions.ReviewAccountBilling"/>, the way invoices and agreements scope "my accounts". The
/// billing review queue, its filters, an item's page and every action on items ask it.
/// </summary>
public interface IBillingReviewAccessService
{
    /// <summary>
    /// Gets the accounts whose billable work a user may review.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    /// <returns>The scope, or <see langword="null"/> when the user may review no billing.</returns>
    Task<AccountScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
}
