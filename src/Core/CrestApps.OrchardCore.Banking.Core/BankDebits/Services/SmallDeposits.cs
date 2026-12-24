using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// The deposits of a check of an account.
/// </summary>
internal static class SmallDeposits
{
    /// <summary>
    /// Cancels the deposits of a check that are in no bank file. The check is closed first, so hearing of it changes nothing.
    /// </summary>
    /// <param name="serviceProvider">Finds the disbursement service, which asks for its own observers and verifiers.</param>
    /// <param name="check">The check.</param>
    /// <param name="reason">Why, in words for staff.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task CancelAsync(IServiceProvider serviceProvider, BankAccountCheck check, string reason, CancellationToken cancellationToken)
    {
        var store = serviceProvider.GetRequiredService<IDisbursementStore>();
        var service = serviceProvider.GetRequiredService<IDisbursementService>();

        // Found by what they are for: a check that stopped after its first deposit doesn't know the deposit yet.
        for (var index = 0; index < check.Amounts.Count; index++)
        {
            foreach (var deposit in await store.ListBySourceAsync(DisbursementsConstants.AccountCheckSourceKind, BankAccountCheckService.SourceIdOf(check, index), cancellationToken))
            {
                if (deposit.Status == DisbursementStatus.Pending)
                {
                    await service.CancelAsync(deposit, reason, cancellationToken);
                }
            }
        }
    }
}
