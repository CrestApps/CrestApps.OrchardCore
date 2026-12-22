using CrestApps.Core.Services;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// The durable store for <see cref="PaymentAttempt"/> records. Every provider interaction is written here
/// before the provider is called and updated with the provider's authoritative reference afterwards, so
/// the checkout can always reconcile its own view against what really happened at the gateway. This store
/// is backed by the tenant database, never by a distributed cache, so it survives eviction, expiry, and
/// node failure.
/// </summary>
public interface IPaymentAttemptStore : ICatalog<PaymentAttempt>
{
    /// <summary>
    /// Gets an attempt by its idempotency key, or <c>null</c> when it does not exist. Used to resume a
    /// prior attempt instead of starting a second charge for the same obligation.
    /// </summary>
    /// <param name="idempotencyKey">The idempotency key.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<PaymentAttempt> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads an attempt again from the database, or <see langword="null"/> when it doesn't exist. Finding it by its
    /// identifier returns the copy this scope read before, which may be older than what another process saved since, so a
    /// caller that decides under a lock what becomes of an attempt reads it this way. Changes to the earlier copy must be
    /// saved before, and it must not be saved afterwards.
    /// </summary>
    /// <param name="id">The attempt identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>By default it is found by its identifier, for a store that keeps no copies.</remarks>
    async Task<PaymentAttempt> ReloadAsync(string id, CancellationToken cancellationToken = default)
        => await FindByIdAsync(id, cancellationToken);

    /// <summary>
    /// Gets the attempts without an outcome that pay for one kind of thing, such as transactions.
    /// </summary>
    /// <param name="referenceType">The kind of thing paid for.</param>
    /// <param name="withoutReferenceId">Whether only the attempts that name no single thing are returned, which are those
    /// that pay for several at once.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>By default they are picked from every attempt without an outcome.</remarks>
    async Task<IEnumerable<PaymentAttempt>> GetOpenAsync(string referenceType, bool withoutReferenceId, CancellationToken cancellationToken = default)
        => (await GetPendingAsync(DateTime.MaxValue, cancellationToken) ?? [])
            .Where(attempt => string.Equals(attempt.ReferenceType, referenceType, StringComparison.OrdinalIgnoreCase) &&
                (!withoutReferenceId || string.IsNullOrEmpty(attempt.ReferenceId)));

    /// <summary>
    /// Gets every attempt for a checkout session.
    /// </summary>
    /// <param name="sessionId">The checkout session id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IEnumerable<PaymentAttempt>> GetBySessionAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets every attempt made to pay for the given reference, across all of its checkout sessions. It is the durable
    /// answer to "was this already paid for?", because an attempt is committed before anything that records its
    /// outcome elsewhere.
    /// </summary>
    /// <param name="referenceType">The kind of thing paid for, for example a transaction.</param>
    /// <param name="referenceId">The identifier of the thing paid for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IEnumerable<PaymentAttempt>> GetByReferenceAsync(string referenceType, string referenceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets attempts that are still in a non-terminal state (<see cref="PaymentAttemptState.Created"/> or
    /// <see cref="PaymentAttemptState.Pending"/>) and are older than <paramref name="olderThanUtc"/>, so a
    /// background reconciliation sweep can verify them against the provider.
    /// </summary>
    /// <param name="olderThanUtc">Only attempts last updated before this UTC time are returned.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IEnumerable<PaymentAttempt>> GetPendingAsync(DateTime olderThanUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a page of payment attempts for the administration ledger.
    /// </summary>
    /// <param name="page">The one-based page number.</param>
    /// <param name="pageSize">The page size.</param>
    /// <param name="query">The filter.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<PageResult<PaymentAttempt>> PageAsync(int page, int pageSize, PaymentAttemptQuery query, CancellationToken cancellationToken = default);
}

/// <summary>
/// The filter applied when listing payment attempts in the administration ledger.
/// </summary>
public sealed class PaymentAttemptQuery
{
    /// <summary>
    /// Gets or sets the provider key to restrict the results to.
    /// </summary>
    public string ProviderKey { get; set; }

    /// <summary>
    /// Gets or sets the state to restrict the results to.
    /// </summary>
    public PaymentAttemptState? State { get; set; }

    /// <summary>
    /// Gets or sets the checkout session to restrict the results to.
    /// </summary>
    public string SessionId { get; set; }

    /// <summary>
    /// Gets or sets the gateway's reference of the payment to restrict the results to, such as a payment intent id.
    /// </summary>
    public string ProviderReference { get; set; }
}
