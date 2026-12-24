using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Knows the records of one kind that debits collect money for, such as invoices. Days pass between asking for a debit and
/// its bank file, and the money can arrive another way meanwhile, so the record is asked again before anything is taken.
/// </summary>
/// <remarks>
/// A debit whose <see cref="BankDebit.Source"/> no source answers for waits and never goes in a bank file. Register one with
/// <see cref="BankDebitsServiceCollectionExtensions.AddBankDebitSource{TSource}"/>.
/// </remarks>
public interface IBankDebitSource
{
    /// <summary>
    /// Gets the kind of record it answers for: the kind of <see cref="BankDebit.Source"/>.
    /// </summary>
    string SourceKind { get; }

    /// <summary>
    /// Returns what is still owed for the record of a debit, in the debit's currency and without subtracting the debit
    /// itself.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The amount: zero when nothing is owed or the record is gone, and <see langword="null"/> when it can't be told now, so the debit waits.</returns>
    Task<decimal?> GetOwedAsync(BankDebit debit, CancellationToken cancellationToken = default);
}
