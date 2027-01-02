using CrestApps.OrchardCore.AgenticCommerce.Core.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Stores agent checkouts in YesSql.
/// </summary>
public sealed class AgentCheckoutStore : DocumentCatalog<AgentCheckout, AgentCheckoutIndex>, IAgentCheckoutStore
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgentCheckoutStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public AgentCheckoutStore(ISession session)
        : base(session)
    {
        CollectionName = AgenticCommerceStorage.CollectionName;
    }

    /// <inheritdoc />
    protected override bool CheckConcurrency
        => true;

    /// <inheritdoc />
    public Task<AgentCheckout> FindByOrderIdAsync(string orderId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(orderId);

        return Session.Query<AgentCheckout, AgentCheckoutIndex>(index => index.OrderId == orderId, collection: AgenticCommerceStorage.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<AgentCheckout> FindBySessionIdAsync(string checkoutSessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(checkoutSessionId);

        return Session.Query<AgentCheckout, AgentCheckoutIndex>(index => index.CheckoutSessionId == checkoutSessionId, collection: AgenticCommerceStorage.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AgentCheckout>> ListExpiredAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default)
    {
        var checkouts = await Session.Query<AgentCheckout, AgentCheckoutIndex>(index => !index.IsTerminal && index.ExpiresUtc < utcNow, collection: AgenticCommerceStorage.CollectionName)
            .OrderBy(index => index.ExpiresUtc)
            .Take(take)
            .ListAsync(cancellationToken);

        return checkouts.ToList();
    }

    /// <inheritdoc />
    public Task<int> CountOpenAsync(string platformId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(platformId);

        // Unregistered platforms share one allowance: what any of them has open counts for all of them.
        if (platformId.StartsWith(AgentPlatform.UnregisteredIdPrefix, StringComparison.Ordinal))
        {
            return Session.QueryIndex<AgentCheckoutIndex>(index => index.PlatformId.StartsWith(AgentPlatform.UnregisteredIdPrefix) && !index.IsTerminal, collection: AgenticCommerceStorage.CollectionName)
                .CountAsync(cancellationToken);
        }

        return Session.QueryIndex<AgentCheckoutIndex>(index => index.PlatformId == platformId && index.PlatformOrigin == null && !index.IsTerminal, collection: AgenticCommerceStorage.CollectionName)
            .CountAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<int> CountOpenFromSameOriginAsync(string platformOrigin, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(platformOrigin);

        // A checkout an upgraded site has not indexed again yet has no origin in the index, but its platform's id starts with
        // the start of the origin's key.
        var platformIdStart = (AgentPlatform.UnregisteredIdPrefix + platformOrigin)[..AgentPlatform.UnregisteredOriginKeyLength];

        return Session.QueryIndex<AgentCheckoutIndex>(
                index => !index.IsTerminal &&
                    (index.PlatformOrigin == platformOrigin || (index.PlatformOrigin == null && index.PlatformId.StartsWith(platformIdStart))),
                collection: AgenticCommerceStorage.CollectionName)
            .CountAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<(int Count, IReadOnlyList<AgentCheckout> Checkouts)> PageAsync(AgentCheckoutQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        var checkouts = Session.Query<AgentCheckout, AgentCheckoutIndex>(collection: AgenticCommerceStorage.CollectionName);

        if (!string.IsNullOrEmpty(query?.PlatformId))
        {
            var platformId = query.PlatformId;

            checkouts = checkouts.Where(index => index.PlatformId == platformId);
        }

        if (query?.Ended is { } ended)
        {
            checkouts = checkouts.Where(index => index.IsTerminal == ended);
        }

        if (query?.HasOrder is { } hasOrder)
        {
            checkouts = hasOrder
                ? checkouts.Where(index => index.OrderId != null)
                : checkouts.Where(index => index.OrderId == null);
        }

        var count = await checkouts.CountAsync(cancellationToken);
        var page = await checkouts.OrderByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, [.. page]);
    }
}
