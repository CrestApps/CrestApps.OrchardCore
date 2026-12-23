using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// Checks of bank accounts held in memory.
/// </summary>
internal sealed class InMemoryBankAccountCheckStore : InMemoryCatalog<BankAccountCheck>, IBankAccountCheckStore
{
    public Task<BankAccountCheck> FindLastAsync(string bankAccountId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Where(check => check.BankAccountId == bankAccountId).MaxBy(check => check.CreatedUtc));

    public Task<int> CountAsync(string accountKey, DateTime sinceUtc, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Count(check => check.AccountKey == accountKey && check.CreatedUtc >= sinceUtc));
}
