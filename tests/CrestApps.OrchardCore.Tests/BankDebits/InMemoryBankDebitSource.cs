using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// The balances debits pay. One that no test mentions is owed in full.
/// </summary>
internal sealed class InMemoryBankDebitSource : IBankDebitSource
{
    public string SourceKind => "Transaction";

    public Dictionary<string, decimal?> Owed { get; } = new(StringComparer.Ordinal);

    public Task<decimal?> GetOwedAsync(BankDebit debit, CancellationToken cancellationToken = default)
        => Task.FromResult(Owed.TryGetValue(debit.Source.Id, out var owed) ? owed : debit.Amount);
}
