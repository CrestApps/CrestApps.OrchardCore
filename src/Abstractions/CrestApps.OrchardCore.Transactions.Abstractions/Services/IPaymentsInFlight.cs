using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Tells which transactions have a payment in flight: accepted by the provider and settling, or sent to a provider that
/// never answered. What is owed is not paid yet, but it is not late either and must not be charged again: reminders,
/// overdue notices and late fees wait, and another payment is refused, until the payment clears or fails.
/// </summary>
/// <remarks>
/// It reads the payment attempts, the one record of what a provider was asked, so it can't disagree with them. An attempt
/// is in flight when <see cref="PaymentAttemptExtensions.IsInFlight"/> says so.
/// </remarks>
public interface IPaymentsInFlight
{
    /// <summary>
    /// Finds the payment in flight for a transaction, on its own or together with others, or <see langword="null"/> when
    /// there is none.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<PaymentAttempt> FindAsync(string transactionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists every transaction that has a payment in flight, with that payment, for a sweep that looks at many
    /// transactions at once.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyDictionary<string, PaymentAttempt>> ListAsync(CancellationToken cancellationToken = default);
}
