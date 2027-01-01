using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Transactions.Services;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="ILiveCheckoutLookup"/>, over <see cref="CheckoutSessionIndex"/> and the payment attempts.
/// </summary>
public sealed class LiveCheckoutLookup : ILiveCheckoutLookup
{
    // How many checkouts are looked up in one query, well within what a database takes as parameters.
    private const int BatchSize = 500;

    private readonly ISession _session;
    private readonly IPaymentAttemptStore _attempts;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveCheckoutLookup"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="attempts">The payment attempts.</param>
    /// <param name="distributedLock">The lock a checkout's begin holds while it talks to the provider.</param>
    /// <param name="clock">The clock.</param>
    public LiveCheckoutLookup(
        ISession session,
        IPaymentAttemptStore attempts,
        IDistributedLock distributedLock,
        IClock clock)
    {
        _session = session;
        _attempts = attempts;
        _distributedLock = distributedLock;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> ListLiveSessionIdsAsync(string networkKey, string ownerId, int limit, CancellationToken cancellationToken = default)
    {
        var ids = new List<string>();

        if (limit <= 0)
        {
            return ids;
        }

        if (CheckoutSessionIndexProvider.HashNetwork(networkKey) is { } hash)
        {
            var fromNetwork = await _session.QueryIndex<CheckoutSessionIndex>(index => index.ClientNetworkHash == hash &&
                    (index.Status == CheckoutSessionStatus.Pending || index.Status == CheckoutSessionStatus.AwaitingProvider || index.Status == CheckoutSessionStatus.PaymentPending))
                .OrderByDescending(index => index.ModifiedUtc)
                .Take(limit)
                .ListAsync(cancellationToken);

            ids.AddRange(fromNetwork.Select(index => index.SessionId));
        }

        if (!string.IsNullOrEmpty(ownerId) && ids.Count < limit)
        {
            var ofCustomer = await _session.QueryIndex<CheckoutSessionIndex>(index => index.OwnerId == ownerId &&
                    (index.Status == CheckoutSessionStatus.Pending || index.Status == CheckoutSessionStatus.AwaitingProvider || index.Status == CheckoutSessionStatus.PaymentPending))
                .OrderByDescending(index => index.ModifiedUtc)
                .Take(limit)
                .ListAsync(cancellationToken);

            ids.AddRange(ofCustomer.Select(index => index.SessionId));
        }

        return [.. ids.Distinct(StringComparer.Ordinal).Take(limit)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<string>> ListEndedSessionIdsAsync(IEnumerable<string> sessionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionIds);

        var ended = new HashSet<string>(StringComparer.Ordinal);

        foreach (var batch in sessionIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            var found = await _session.QueryIndex<CheckoutSessionIndex>(index => index.SessionId.IsIn(batch) &&
                    (index.Status == CheckoutSessionStatus.Failed || index.Status == CheckoutSessionStatus.Canceled || index.Status == CheckoutSessionStatus.Expired))
                .ListAsync(cancellationToken);

            ended.UnionWith(found.Select(index => index.SessionId));
        }

        return ended;
    }

    /// <inheritdoc/>
    public async Task<bool> MayStillTakeMoneyAsync(CheckoutPaymentHold hold, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(hold?.SessionId))
        {
            return false;
        }

        var sessionId = hold.SessionId;
        var holder = await _session.QueryIndex<CheckoutSessionIndex>(index => index.SessionId == sessionId).FirstOrDefaultAsync(cancellationToken);

        return await CheckoutPaymentHoldStates.GetAsync(hold, holder?.Status, _attempts, _distributedLock, _clock.UtcNow, cancellationToken: cancellationToken) != CheckoutPaymentHoldState.Free;
    }

    /// <inheritdoc/>
    public async Task<string> FindOwnerIdAsync(string sessionId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(sessionId)
            ? null
            : (await _session.QueryIndex<CheckoutSessionIndex>(index => index.SessionId == sessionId).FirstOrDefaultAsync(cancellationToken))?.OwnerId;
}
