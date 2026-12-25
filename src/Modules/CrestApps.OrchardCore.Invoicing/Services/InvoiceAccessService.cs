using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// The accounts whose invoices a member of staff may see (plan 16.2): every invoice with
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

/// <summary>
/// Resolves the invoice scope from the user's permissions and the accounts they look after.
/// </summary>
public sealed class InvoiceAccessService : IInvoiceAccessService
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IAccountScopeService> _accountScopes;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoiceAccessService"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accountScopes">The account scope, registered by the Account Team feature when it is on.</param>
    public InvoiceAccessService(IAuthorizationService authorizationService, IEnumerable<IAccountScopeService> accountScopes)
    {
        _authorizationService = authorizationService;
        _accountScopes = accountScopes;
    }

    /// <inheritdoc/>
    public async Task<AccountScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ViewInvoices))
        {
            return AccountScope.Everything;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId) || !await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ViewAccountInvoices))
        {
            return null;
        }

        var accountIds = new List<string>();

        foreach (var accountScope in _accountScopes)
        {
            accountIds.AddRange(await accountScope.GetAccountIdsAsync(userId, cancellationToken));
        }

        return AccountScope.Of(accountIds);
    }
}

/// <summary>
/// Applies an invoice scope.
/// </summary>
public static class InvoiceAccessExtensions
{
    /// <summary>
    /// Gets whether an invoice is billed to an account in the scope.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="invoice">The invoice.</param>
    /// <returns><see langword="true"/> when the scope holds the invoice.</returns>
    public static bool Includes(this AccountScope scope, Invoice invoice)
        => scope is not null
            && invoice is not null
            && (scope.All || (invoice.BillTo?.Party is { Kind: PartyKinds.Account } party && scope.Includes(party.Id)));

    /// <summary>
    /// Gets the bill-to parties of a scope limited to some accounts, to narrow an <see cref="InvoiceQuery"/>.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The parties, or <see langword="null"/> for every invoice.</returns>
    public static IList<PartyRef> BillToParties(this AccountScope scope)
        => scope.All ? null : [.. scope.AccountIds.Select(id => new PartyRef(PartyKinds.Account, id))];
}
