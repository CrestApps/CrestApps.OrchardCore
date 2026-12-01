namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Finds the checkouts still being paid that a network, a customer or an agent platform's buyers began, so the card-testing
/// protection can cancel their payments once it blocks that network, customer or platform.
/// </summary>
public interface ILiveCheckoutLookup
{
    /// <summary>
    /// Lists the ids of the live checkouts (pending, waiting on the provider or on a payment) whose payment was begun from
    /// a network or by a buyer of an agent platform, or that belong to a customer, the most recently changed first.
    /// </summary>
    /// <param name="networkKey">The network key (<c>CheckoutClientInfo.NetworkKey</c>), or <see langword="null"/>.</param>
    /// <param name="ownerId">The customer's user id, or <see langword="null"/>.</param>
    /// <param name="agentPlatformKey">An agent platform's key (<c>ClientNetworkKey.GetAgentPlatform</c>), or <see langword="null"/>.</param>
    /// <param name="limit">The most checkouts to list.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<string>> ListLiveSessionIdsAsync(string networkKey, string ownerId, string agentPlatformKey, int limit, CancellationToken cancellationToken = default);
}
