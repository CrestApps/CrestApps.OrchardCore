using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// The checks of bank accounts by small deposits. Saving a copy another request changed meanwhile fails.
/// </summary>
public interface IBankAccountCheckStore : ICatalog<BankAccountCheck>
{
    /// <summary>
    /// Reads the last check of an account from the database, also when the unit of work read it before.
    /// </summary>
    /// <param name="bankAccountId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankAccountCheck> FindLastAsync(string bankAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the checks of one account number, whoever added it.
    /// </summary>
    /// <param name="accountKey">The bank and the last digits.</param>
    /// <param name="sinceUtc">The first moment that counts, in UTC.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<int> CountAsync(string accountKey, DateTime sinceUtc, CancellationToken cancellationToken = default);
}
