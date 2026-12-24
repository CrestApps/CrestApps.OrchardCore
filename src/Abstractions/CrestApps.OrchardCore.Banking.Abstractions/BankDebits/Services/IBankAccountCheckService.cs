using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Lets the holder of an account report the amounts of the two small deposits that check it.
/// </summary>
public interface IBankAccountCheckService
{
    /// <summary>
    /// Says where the last check of the account's present numbers stands.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state, or <see langword="null"/> without a check.</returns>
    Task<BankAccountCheckState> GetStateAsync(BankAccount account, CancellationToken cancellationToken = default);

    /// <summary>
    /// Compares the amounts, in either order. Every answer counts as a try and is saved before it is given. The caller has
    /// checked that the person may act for the account's owner.
    /// </summary>
    /// <param name="bankAccountId">The account.</param>
    /// <param name="first">One amount in dollars, such as 0.32.</param>
    /// <param name="second">The other amount.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankAccountCheckResult> ConfirmAsync(string bankAccountId, decimal first, decimal second, CancellationToken cancellationToken = default);
}
