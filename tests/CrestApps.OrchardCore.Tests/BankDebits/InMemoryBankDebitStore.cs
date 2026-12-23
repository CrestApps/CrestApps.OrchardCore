using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// Bank debits held in memory.
/// </summary>
internal sealed class InMemoryBankDebitStore : InMemoryCatalog<BankDebit>, IBankDebitStore
{
    public Task<BankDebit> ReloadAsync(string id, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(debit => debit.ItemId == id));

    public Task<BankDebit> FindByKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(debit => debit.IdempotencyKey == idempotencyKey));

    public Task<BankDebit> FindOpenAsync(RecordRef source, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(debit => debit.IsOpen && debit.Source == source));

    public Task<IReadOnlyList<BankDebit>> ListStoppingAsync(string bankAccountId, string authorizationId, CancellationToken cancellationToken = default)
        => List(debit => debit.Status == BankDebitStatus.Returned
            && !string.IsNullOrEmpty(debit.Current?.ReturnCode)
            && debit.Failure is BankDebitFailure.AccountUnusable or BankDebitFailure.AuthorizationRevoked
            && (debit.BankAccountId == bankAccountId || debit.AuthorizationId == authorizationId));

    public Task<IReadOnlyList<string>> ListOpenIdsAsync(string bankAccountId, string authorizationId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([.. Entries
            .Where(debit => debit.IsOpen && ((bankAccountId is not null && debit.BankAccountId == bankAccountId) || (authorizationId is not null && debit.AuthorizationId == authorizationId)))
            .Select(debit => debit.ItemId)]);

    // As BankDebitIndexProvider writes the due day.
    public Task<IReadOnlyList<BankDebit>> ListDueAsync(BankDebitStatus status, DateOnly? day, int take, CancellationToken cancellationToken = default)
        => List(debit => debit.Status == status
            && (day is null || DueOf(debit) is not { } due || due <= day), take);

    public Task<IReadOnlyList<BankDebit>> ListByFileAsync(string fileId, CancellationToken cancellationToken = default)
        => List(debit => debit.Current?.FileId == fileId);

    public Task<bool> UsesBankAccountAsync(string bankAccountId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Any(debit => debit.BankAccountId == bankAccountId));

    public async Task<(int Count, IReadOnlyList<BankDebit> Debits)> ListPageAsync(BankDebitQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        var debits = await List(debit => (query.Status is null || debit.Status == query.Status) && (!query.NeedsReview || debit.NeedsReview));

        return (debits.Count, [.. debits.Skip(skip).Take(take)]);
    }

    private static DateOnly? DueOf(BankDebit debit)
        => debit.Status switch
        {
            BankDebitStatus.Created => debit.NotBefore,
            BankDebitStatus.Transmitted => debit.Current?.EffectiveDate,
            BankDebitStatus.Settling => debit.Current?.ClearsOn,
            _ => null,
        };

    private Task<IReadOnlyList<BankDebit>> List(Func<BankDebit, bool> matches, int take = int.MaxValue)
        => Task.FromResult<IReadOnlyList<BankDebit>>([.. Entries.Where(matches).OrderBy(debit => debit.CreatedUtc).Take(take)]);
}
