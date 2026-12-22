using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Says what is still owed on the balance a debit pays. Payments, credits, write-offs and adjustments all lower it.
/// </summary>
internal sealed class TransactionBankDebitSource : IBankDebitSource
{
    private readonly ITransactionManager _transactions;

    /// <summary>
    /// Initializes a new instance of the <see cref="TransactionBankDebitSource"/> class.
    /// </summary>
    /// <param name="transactions">Finds the balances.</param>
    public TransactionBankDebitSource(ITransactionManager transactions)
    {
        _transactions = transactions;
    }

    /// <inheritdoc />
    public string SourceKind => TransactionsConstants.RecordKind;

    /// <inheritdoc />
    public async Task<decimal?> GetOwedAsync(BankDebit debit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(debit);

        return await _transactions.FindByIdAsync(debit.Source.Id, cancellationToken) is { } transaction
            && string.Equals(transaction.Currency, debit.Currency, StringComparison.OrdinalIgnoreCase)
            && TransactionStateMachine.CanRecordPayment(transaction)
                ? transaction.OutstandingAmount
                : 0m;
    }
}
