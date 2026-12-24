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
        if (services.GetService<IPaymentAuthorizationService>() is { } authorizations)
        {
            // They come in the order they were made, which is not always the order they were signed in.
            var signed = (await authorizations.ListForPayersAsync([account.Owner], cancellationToken))
                .Where(authorization => IsSignedFor(authorization, account))
                .OrderByDescending(authorization => authorization.GrantedUtc);

            foreach (var authorization in signed)
            {
                if (authorization.TryGet<BankDebitAuthorizationDetails>(out var details))
                {
                    return details.HolderType == BankAccountHolderType.Business;
                }
            }
        }

        return account.Owner.Kind == PartyKinds.Account;
    }

    // An authorization keeps the last digits the owner saw. A correction by the bank is still the same account; other numbers
    // a person entered may be anyone's.
    private static bool IsSignedFor(PaymentAuthorization authorization, BankAccount account)
        => authorization.GrantedUtc is { } granted
            && authorization.Rail == PaymentAuthorizationsConstants.Rails.BankDebit
            && !string.IsNullOrEmpty(authorization.Last4)
            && !BankAccountNumberHistory.WasReplacedSince(account, granted)
            && string.Equals(authorization.Last4, BankAccountNumberHistory.LastDigitsAt(account, granted), StringComparison.Ordinal);
}
