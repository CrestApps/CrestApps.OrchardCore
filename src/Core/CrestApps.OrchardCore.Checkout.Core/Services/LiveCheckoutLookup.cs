using CrestApps.OrchardCore.Checkout.Core.Indexes;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="ILiveCheckoutLookup"/>, over <see cref="CheckoutSessionIndex"/>.
/// </summary>
public sealed class LiveCheckoutLookup : ILiveCheckoutLookup
{
    // How many checkouts are looked up in one query, well within what a database takes as parameters.
    private const int BatchSize = 500;

    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveCheckoutLookup"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public LiveCheckoutLookup(ISession session)
    {
        _session = session;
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
}
