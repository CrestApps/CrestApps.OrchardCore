using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// An <see cref="ITransactionEventHandler"/> that records every event it is told about, so a test can assert exactly
/// which lifecycle events a change raised.
/// </summary>
internal sealed class RecordingTransactionEventHandler : ITransactionEventHandler
{
    public List<string> Created { get; } = [];

    public List<(string TransactionId, TransactionStatus Previous, TransactionStatus Current)> StatusChanges { get; } = [];

    public List<(string TransactionId, string Reason)> Canceled { get; } = [];

    public List<string> Overdue { get; } = [];

    public List<(string TransactionId, string EventId, decimal? Amount)> Refunded { get; } = [];

    public List<(string TransactionId, string ReversalId, string ReversedId)> Reversed { get; } = [];

    // Why the charges of a saved payment method that will be tried again were not taken, as the payer is told.
    public List<string> DeclineReasons { get; } = [];

    public int Count
        => Created.Count + StatusChanges.Count + Canceled.Count + Overdue.Count + Refunded.Count + Reversed.Count;

    public Task AutoChargeDeclinedAsync(Transaction transaction, string reason, DateTime nextAttemptUtc, CancellationToken cancellationToken = default)
    {
        DeclineReasons.Add(reason);

        return Task.CompletedTask;
    }

    public Task ReversedAsync(Transaction transaction, TransactionEvent reversal, TransactionEvent reversed, CancellationToken cancellationToken = default)
    {
        Reversed.Add((transaction.ItemId, reversal.Id, reversed.Id));

        return Task.CompletedTask;
    }

    public Task RefundedAsync(Transaction transaction, TransactionEvent refund, CancellationToken cancellationToken = default)
    {
        Refunded.Add((transaction.ItemId, refund.Id, refund.Amount));

        return Task.CompletedTask;
    }

    public Task CreatedAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        Created.Add(transaction.ItemId);

        return Task.CompletedTask;
    }

    public Task StatusChangedAsync(Transaction transaction, TransactionStatus previous, TransactionStatus current, CancellationToken cancellationToken = default)
    {
        StatusChanges.Add((transaction.ItemId, previous, current));

        return Task.CompletedTask;
    }

    public Task CanceledAsync(Transaction transaction, string reason, CancellationToken cancellationToken = default)
    {
        Canceled.Add((transaction.ItemId, reason));

        return Task.CompletedTask;
    }

    public Task BecameOverdueAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        Overdue.Add(transaction.ItemId);

        return Task.CompletedTask;
    }
}
