using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Core;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// The accounts whose invoices a member of staff may see: every invoice with
/// <see cref="InvoicingPermissions.ViewInvoices"/> (which every invoicing duty implies), else the invoices billed to the
/// accounts they look after with <see cref="InvoicingPermissions.ViewAccountInvoices"/>. The admin invoice list and
/// pages and the invoice data sets ask it before they read.
/// </summary>
public interface IInvoiceAccessService
{
    /// <summary>
    /// Gets the accounts whose invoices a user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    /// <returns>The scope, or <see langword="null"/> when the user may see no invoice.</returns>
    Task<AccountScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
}
