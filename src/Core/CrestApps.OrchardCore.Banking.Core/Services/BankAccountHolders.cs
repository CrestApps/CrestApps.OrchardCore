using CrestApps.Core;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Banking.Core.Services;

/// <summary>
/// Tells whether a business or a person holds a payee's bank account. Entries that check the account go to a business as
/// CCD and to a person as PPD.
/// </summary>
internal static class BankAccountHolders
{
    /// <summary>
    /// Returns whether a business holds the account.
    /// </summary>
    /// <param name="services">The services. Without Payment Authorizations only the owner is looked at.</param>
    /// <param name="account">The account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>
    /// What the owner said when they last signed an authorization to debit it. Accounts are mostly checked before anyone
    /// signs: then, whether an organization owns it, as the page that asks for the authorization assumes.
    /// </returns>
    public static async Task<bool> IsBusinessAsync(IServiceProvider services, BankAccount account, CancellationToken cancellationToken)
    {
        var digits = BankAccountNumbers.LastDigits(account);

        if (!string.IsNullOrEmpty(digits) && services.GetService<IPaymentAuthorizationService>() is { } authorizations)
        {
            foreach (var authorization in await authorizations.ListForPayersAsync([account.Owner], cancellationToken))
            {
                if (authorization.GrantedUtc is not null
                    && authorization.Rail == PaymentAuthorizationsConstants.Rails.BankDebit
                    && string.Equals(authorization.Last4, digits, StringComparison.Ordinal)
                    && authorization.TryGet<BankDebitAuthorizationDetails>(out var details))
                {
                    return details.HolderType == BankAccountHolderType.Business;
                }
            }
        }

        return account.Owner.Kind == PartyKinds.Account;
    }
}
