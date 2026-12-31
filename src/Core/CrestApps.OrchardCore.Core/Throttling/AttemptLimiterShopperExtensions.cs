using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Core.Throttling;

/// <summary>
/// Counts what shoppers start, such as checkouts, on the shared attempt limiter.
/// </summary>
public static class AttemptLimiterShopperExtensions
{
    /// <summary>
    /// Counts one attempt of the shopper who sent the request (<see cref="ClientNetworkKey.ForShopper"/>). One who can't be
    /// told apart from the store's other shoppers is not counted.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <param name="policyName">The policy.</param>
    /// <param name="httpContext">The request.</param>
    /// <param name="signedInByUser">Whether a signed-in shopper counts on their own whatever their network.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task<AttemptLimitResult> AcquireForShopperAsync(
        this IAttemptLimiter limiter,
        string policyName,
        HttpContext httpContext,
        bool signedInByUser = false,
        CancellationToken cancellationToken = default)
        => limiter.AcquireForShopperAsync(policyName, ClientNetworkKey.ForShopper(httpContext, signedInByUser), cancellationToken);

    /// <summary>
    /// Counts one attempt under a shopper's key (<see cref="ClientNetworkKey.ForShopper"/>); a <see langword="null"/> key is
    /// not counted.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <param name="policyName">The policy.</param>
    /// <param name="shopperKey">The shopper's key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task<AttemptLimitResult> AcquireForShopperAsync(
        this IAttemptLimiter limiter,
        string policyName,
        string shopperKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limiter);

        return shopperKey is null
            ? Task.FromResult(AttemptLimitResult.Unlimited)
            : limiter.AcquireAsync(policyName, shopperKey, cancellationToken);
    }

    /// <summary>
    /// Counts one attempt of the shopper who sent the request, as
    /// <see cref="AcquireForShopperAsync(IAttemptLimiter, string, HttpContext, bool, CancellationToken)"/> does, and, when
    /// their network can be one that every visitor shares (<see cref="ClientNetworkKey.IsUnappliedPrivateProxy(HttpContext)"/>),
    /// one attempt of that network under a second policy. Use it for what must never go without a limit, such as a form that
    /// anyone can send and that takes a time or sends an e-mail: the first policy leaves out the guests there, who can't be
    /// told apart. The second policy counts all of them together, so its limit is much higher than one shopper's.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <param name="policyName">The policy of one shopper.</param>
    /// <param name="sharedNetworkPolicyName">The policy of a network that every visitor may share.</param>
    /// <param name="httpContext">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<AttemptLimitResult> AcquireForShopperAndSharedNetworkAsync(
        this IAttemptLimiter limiter,
        string policyName,
        string sharedNetworkPolicyName,
        HttpContext httpContext,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limiter);

        if (!ClientNetworkKey.IsUnappliedPrivateProxy(httpContext))
        {
            return await limiter.AcquireForShopperAsync(policyName, httpContext, cancellationToken: cancellationToken);
        }

        var shopperKey = ClientNetworkKey.ForShopper(httpContext);

        // A shopper who used up their own limit takes nothing from the network's, which the others need.
        if (shopperKey is not null && await limiter.PeekAsync(policyName, shopperKey, cancellationToken) is { Allowed: false } usedUp)
        {
            return usedUp;
        }

        // The network is counted before the shopper: an attempt it refuses because of the others takes nothing from the
        // shopper's own limit, whose window would go on after the network's ended.
        var network = await limiter.AcquireAsync(sharedNetworkPolicyName, ClientNetworkKey.NetworkOnly(httpContext), cancellationToken);

        return network.Allowed && shopperKey is not null
            ? await limiter.AcquireAsync(policyName, shopperKey, cancellationToken)
            : network;
    }
}
