using CrestApps.OrchardCore.Checkout.Core.Indexes;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="ILiveCheckoutLookup"/>, over <see cref="CheckoutSessionIndex"/>.
/// </summary>
public sealed class LiveCheckoutLookup : ILiveCheckoutLookup
{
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
    public async Task<IReadOnlyList<string>> ListLiveSessionIdsAsync(string networkKey, string ownerId, string agentPlatformKey, int limit, CancellationToken cancellationToken = default)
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

        if (CheckoutSessionIndexProvider.HashNetwork(agentPlatformKey) is { } platformHash && ids.Count < limit)
        {
            var ofPlatform = await _session.QueryIndex<CheckoutSessionIndex>(index => index.ClientPlatformHash == platformHash &&
                    (index.Status == CheckoutSessionStatus.Pending || index.Status == CheckoutSessionStatus.AwaitingProvider || index.Status == CheckoutSessionStatus.PaymentPending))
                .OrderByDescending(index => index.ModifiedUtc)
                .Take(limit)
                .ListAsync(cancellationToken);

            ids.AddRange(ofPlatform.Select(index => index.SessionId));
        }

        return [.. ids.Distinct(StringComparer.Ordinal).Take(limit)];
    }
}
