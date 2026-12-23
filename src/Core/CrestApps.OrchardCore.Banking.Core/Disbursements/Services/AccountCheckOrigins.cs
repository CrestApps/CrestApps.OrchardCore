using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;

namespace CrestApps.OrchardCore.Banking.Disbursements.Core.Services;

/// <summary>
/// Finds the account of the business that test entries and small deposits come from.
/// </summary>
internal static class AccountCheckOrigins
{
    /// <summary>
    /// Finds the first account of the business, by name, that an ACH originator sends from.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="profiles">The ACH originators.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<BankAccount> FindAsync(IBankAccountManager bankAccounts, IAchOriginatorProfileService profiles, CancellationToken cancellationToken)
    {
        foreach (var candidate in (await bankAccounts.ListByOwnersAsync([default], cancellationToken))
            .Where(entry => entry.Status != BankAccountStatus.Closed)
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (await profiles.FindForAccountAsync(candidate, cancellationToken) is not null)
            {
                return candidate;
            }
        }

        return null;
    }
}
