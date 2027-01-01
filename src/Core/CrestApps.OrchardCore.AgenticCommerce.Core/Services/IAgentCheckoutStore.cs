using CrestApps.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Stores agent checkouts.
/// </summary>
public interface IAgentCheckoutStore : ICatalog<AgentCheckout>
{
    /// <summary>
    /// Returns the agent checkout of an order, or <see langword="null"/>.
    /// </summary>
    /// <param name="orderId">The order's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<AgentCheckout> FindByOrderIdAsync(string orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the agent checkout a store checkout holds, or <see langword="null"/>.
    /// </summary>
    /// <param name="checkoutSessionId">The store checkout's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<AgentCheckout> FindBySessionIdAsync(string checkoutSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns open agent checkouts that expired before a time.
    /// </summary>
    /// <param name="utcNow">The time.</param>
    /// <param name="take">How many at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<AgentCheckout>> ListExpiredAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns how many open agent checkouts a platform has.
    /// </summary>
    /// <param name="platformId">The platform's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <remarks>Unregistered UCP platforms (ids that start with <see cref="AgentPlatform.UnregisteredIdPrefix"/>) share one
    /// allowance, so the count for any of them is the count for all of them. Checkouts of the store's own assistant that
    /// count for a shopper (<see cref="AgentCheckoutAllowance.GetShopperKey"/>) are left out.</remarks>
    Task<int> CountOpenAsync(string platformId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns how many open agent checkouts the unregistered UCP platforms whose profiles are on an origin have, or one
    /// shopper of the store's own assistant.
    /// </summary>
    /// <param name="platformOrigin">The key of the origin, from <see cref="AgentPlatformAddress.GetOriginKey"/>, or of the
    /// shopper, from <see cref="AgentCheckoutAllowance.GetShopperKey"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<int> CountOpenFromSameOriginAsync(string platformOrigin, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a page of agent checkouts, newest first, with how many match.
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<(int Count, IReadOnlyList<AgentCheckout> Checkouts)> PageAsync(AgentCheckoutQuery query, int skip, int take, CancellationToken cancellationToken = default);
}
