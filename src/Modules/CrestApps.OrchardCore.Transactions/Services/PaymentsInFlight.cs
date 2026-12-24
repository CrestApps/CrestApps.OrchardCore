using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// The default <see cref="IPaymentsInFlight"/>. The attempts belong to the Checkout feature, so without it nothing is ever
/// in flight.
/// </summary>
public sealed class PaymentsInFlight : IPaymentsInFlight
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentsInFlight"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider the payment attempts and the checkouts are resolved from when they
    /// are needed, because the checkout depends on the transaction services.</param>
    public PaymentsInFlight(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    public async Task<PaymentAttempt> FindAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(transactionId) || _serviceProvider.GetService<IPaymentAttemptStore>() is not { } attemptStore)
        {
            return null;
        }

        var own = (await attemptStore.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transactionId, cancellationToken) ?? [])
            .Where(attempt => attempt.IsInFlight())
            .OrderByDescending(attempt => attempt.CreatedUtc)
            .FirstOrDefault();

        if (own is not null)
        {
            return own;
        }

        // One payment of several balances names none of them; its checkout lists them.
        foreach (var attempt in await ListOpenAsync(attemptStore, withoutReferenceId: true, cancellationToken))
        {
            if ((await SharedPaymentAttempts.GetTransactionIdsAsync(_serviceProvider, attempt, cancellationToken)).Contains(transactionId, StringComparer.Ordinal))
            {
                return attempt;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, PaymentAttempt>> ListAsync(CancellationToken cancellationToken = default)
    {
        var inFlight = new Dictionary<string, PaymentAttempt>(StringComparer.Ordinal);

        if (_serviceProvider.GetService<IPaymentAttemptStore>() is not { } attemptStore)
        {
            return inFlight;
        }

        foreach (var attempt in await ListOpenAsync(attemptStore, withoutReferenceId: false, cancellationToken))
        {
            if (!string.IsNullOrEmpty(attempt.ReferenceId))
            {
                inFlight.TryAdd(attempt.ReferenceId, attempt);

                continue;
            }

            foreach (var transactionId in await SharedPaymentAttempts.GetTransactionIdsAsync(_serviceProvider, attempt, cancellationToken))
            {
                inFlight.TryAdd(transactionId, attempt);
            }
        }

        return inFlight;
    }

    private static async Task<IEnumerable<PaymentAttempt>> ListOpenAsync(IPaymentAttemptStore attemptStore, bool withoutReferenceId, CancellationToken cancellationToken)
        => (await attemptStore.GetOpenAsync(TransactionsConstants.ReferenceTypes.Transaction, withoutReferenceId, cancellationToken) ?? [])
            .Where(attempt => attempt.IsInFlight())
            .OrderByDescending(attempt => attempt.CreatedUtc)
            .ToArray();
}
