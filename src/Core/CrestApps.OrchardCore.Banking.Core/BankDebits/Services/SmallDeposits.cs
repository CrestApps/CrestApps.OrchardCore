using CrestApps.OrchardCore.Banking.BankDebits.Models;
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

        foreach (var id in check.DisbursementIds.ToArray())
        {
            if (await store.FindByIdAsync(id, cancellationToken) is { Status: DisbursementStatus.Pending } deposit)
            {
                await service.CancelAsync(deposit, reason, cancellationToken);
            }
        }
    }
}
