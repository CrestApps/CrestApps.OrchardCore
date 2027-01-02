using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.Disbursements;

/// <summary>
/// Helps those who record disbursements.
/// </summary>
public static class DisbursementServiceExtensions
{
    /// <summary>
    /// Finds how money goes by bank transfer from one of the business's accounts: by ACH from an American one, by EFT from
    /// one an EFT file format reaches.
    /// </summary>
    /// <param name="service">The disbursement service.</param>
    /// <param name="account">The account the money leaves from.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The method of the first provider that can send from it, and <see cref="DisbursementsConstants.Methods.Ach"/> when none can.</returns>
    public static async Task<string> FindBankTransferMethodAsync(this IDisbursementService service, BankAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(service);

        if (account is not null)
        {
            foreach (var provider in service.Providers ?? [])
            {
                if (provider.SendsToBankAccounts && await provider.CanSendFromAsync(account, cancellationToken))
                {
                    return provider.Method;
                }
            }
        }

        return DisbursementsConstants.Methods.Ach;
    }
}
