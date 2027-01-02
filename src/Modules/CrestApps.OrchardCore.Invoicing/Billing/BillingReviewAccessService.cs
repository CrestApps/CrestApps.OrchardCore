using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Resolves the billing review scope from the user's permissions and the accounts they look after.
/// </summary>
public sealed class BillingReviewAccessService : IBillingReviewAccessService
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IAccountScopeService> _accountScopes;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingReviewAccessService"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accountScopes">The account scope, registered by the Account Team feature when it is on.</param>
    public BillingReviewAccessService(IAuthorizationService authorizationService, IEnumerable<IAccountScopeService> accountScopes)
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

        if (await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ReviewBilling))
        {
            return AccountScope.Everything;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId) || !await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ReviewAccountBilling))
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
