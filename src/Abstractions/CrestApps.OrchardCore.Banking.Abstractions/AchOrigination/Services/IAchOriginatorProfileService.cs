using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Services;

/// <summary>
/// Finds the originator profile of one of the business's bank accounts.
/// </summary>
public interface IAchOriginatorProfileService
{
    /// <summary>
    /// Finds the profile an account sends files with.
    /// </summary>
    /// <param name="account">The bank account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The profile that is on, or <see langword="null"/> when the account has none.</returns>
    Task<AchOriginatorProfile> FindForAccountAsync(BankAccount account, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the entry description an account's payments carry, such as PAYROLL, from its profile, on or off. Another
    /// way of sending ACH from the account, which needs no profile that is on, uses the same words.
    /// </summary>
    /// <param name="account">The bank account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The description, or <see langword="null"/> when the account has none.</returns>
    Task<string> FindEntryDescriptionAsync(BankAccount account, CancellationToken cancellationToken = default);
}
