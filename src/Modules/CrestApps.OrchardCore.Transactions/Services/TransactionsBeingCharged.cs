namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// The transactions this scope is charging to a saved payment method, so the check that refuses a second payment of the
/// same debt (<see cref="PaymentInFlightGate"/>) lets the charge's own checkout begin.
/// </summary>
public sealed class TransactionsBeingCharged
{
    private readonly HashSet<string> _transactionIds = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets whether this scope is charging the transaction.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    public bool Contains(string transactionId)
        => _transactionIds.Contains(transactionId);

    /// <summary>
    /// Notes that this scope charges the transaction until the result is disposed.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    public IDisposable Begin(string transactionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(transactionId);

        _transactionIds.Add(transactionId);

        return new Charge(this, transactionId);
    }

    private sealed class Charge : IDisposable
    {
        private readonly TransactionsBeingCharged _owner;
        private readonly string _transactionId;

        public Charge(TransactionsBeingCharged owner, string transactionId)
        {
            _owner = owner;
            _transactionId = transactionId;
        }

        public void Dispose()
            => _owner._transactionIds.Remove(_transactionId);
    }
}
