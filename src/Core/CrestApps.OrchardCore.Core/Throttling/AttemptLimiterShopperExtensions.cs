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
    /// their network can be one that every visitor shares, one attempt of that network under a second policy. That is a
    /// loopback or private address (<see cref="ClientNetworkKey.IsUnappliedPrivateProxy(HttpContext)"/>), or none at all, as
    /// from a proxy that connects over a Unix socket. Use it for what must never go without a limit, such as a form that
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

        if (!IsSharedNetwork(httpContext))
        {
            return await limiter.AcquireForShopperAsync(policyName, httpContext, cancellationToken: cancellationToken);
        }

        var networkKey = ClientNetworkKey.NetworkOnly(httpContext);

        // Nothing tells the guests there apart.
        if (httpContext?.User?.Identity?.IsAuthenticated != true)
        {
            return await limiter.AcquireAsync(sharedNetworkPolicyName, networkKey, cancellationToken);
        }

        var shopperKey = ClientNetworkKey.From(httpContext);

        // A shopper who used up their own limit is refused before the network is counted. Asking and counting are two steps,
        // so attempts sent at the same moment can each be counted for the network; none over the shopper's limit goes ahead.
        if (await limiter.PeekAsync(policyName, shopperKey, cancellationToken) is { Allowed: false } usedUp)
        {
            // Asking records no refusal. Acquiring at the limit records it, in the metric and the log, and counts nothing.
            // Should the shopper's window have ended meanwhile, it counts this attempt for them, and the network is left.
            return (await limiter.AcquireAsync(policyName, shopperKey, cancellationToken)).Allowed
                ? await limiter.AcquireAsync(sharedNetworkPolicyName, networkKey, cancellationToken)
                : usedUp;
        }

        // The network is counted before the shopper: an attempt it refuses because of the others takes nothing from the
        // shopper's own limit, whose window would go on after the network's ended.
        var network = await limiter.AcquireAsync(sharedNetworkPolicyName, networkKey, cancellationToken);

        return network.Allowed
            ? await limiter.AcquireAsync(policyName, shopperKey, cancellationToken)
            : network;
    }

    /// <summary>
    /// Counts one attempt under a key that says who shares the network
    /// (<see cref="ClientNetworkKey.ForShopperOrSharedNetwork(HttpContext, string, bool)"/>): under the first policy for the
    /// shopper, and under the second for a network every visitor may share. Any other key counts under the first alone.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <param name="policyName">The policy of one shopper.</param>
    /// <param name="sharedNetworkPolicyName">The policy of a network that every visitor may share.</param>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<AttemptLimitResult> AcquireForShopperAndSharedNetworkAsync(
        this IAttemptLimiter limiter,
        string policyName,
        string sharedNetworkPolicyName,
        string key,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limiter);
        ArgumentException.ThrowIfNullOrEmpty(key);

        var shopperKey = ClientNetworkKey.GetShopper(key);

        if (ClientNetworkKey.GetSharedNetwork(key) is not { } networkKey)
        {
            return await limiter.AcquireAsync(policyName, shopperKey, cancellationToken);
        }

        if (shopperKey is null)
        {
            return await limiter.AcquireAsync(sharedNetworkPolicyName, networkKey, cancellationToken);
        }

        // An attempt the network refuses because of the others takes nothing from the shopper's own limit, whose window would
        // go on after the network's ended. Acquiring at the limit counts nothing: it records the refusal, which asking
        // doesn't. Should the network's window have ended meanwhile, it counts this attempt.
        if (!(await limiter.PeekAsync(sharedNetworkPolicyName, networkKey, cancellationToken)).Allowed)
        {
            var network = await limiter.AcquireAsync(sharedNetworkPolicyName, networkKey, cancellationToken);

            return network.Allowed
                ? await limiter.AcquireAsync(policyName, shopperKey, cancellationToken)
                : network;
        }

        // The shopper is counted before the network, so attempts they send together take no more from the others than their
        // own limit lets through.
        var shopper = await limiter.AcquireAsync(policyName, shopperKey, cancellationToken);

        return shopper.Allowed
            ? await limiter.AcquireAsync(sharedNetworkPolicyName, networkKey, cancellationToken)
            : shopper;
    }

    /// <summary>
    /// Says, without counting, whether the shopper a key names
    /// (<see cref="ClientNetworkKey.ForShopperOrSharedNetwork(HttpContext, string, bool)"/>) may still try, for what counts
    /// only when it fails, such as a wrong code: neither they nor a network every visitor may share used up their limit.
    /// Hold <see cref="AttemptLockExtensions.TryAcquireAttemptLockAsync"/> from here until the failure is recorded with
    /// <see cref="RecordFailureForShopperAndSharedNetworkAsync"/>, or tries sent together all go ahead.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <param name="policyName">The policy of one shopper.</param>
    /// <param name="sharedNetworkPolicyName">The policy of a network that every visitor may share.</param>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<AttemptLimitResult> PeekForShopperAndSharedNetworkAsync(
        this IAttemptLimiter limiter,
        string policyName,
        string sharedNetworkPolicyName,
        string key,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limiter);
        ArgumentException.ThrowIfNullOrEmpty(key);

        var shopper = ClientNetworkKey.GetShopper(key) is { } shopperKey
            ? await limiter.PeekAsync(policyName, shopperKey, cancellationToken)
            : AttemptLimitResult.Unlimited;

        return shopper.Allowed && ClientNetworkKey.GetSharedNetwork(key) is { } networkKey
            ? await limiter.PeekAsync(sharedNetworkPolicyName, networkKey, cancellationToken)
            : shopper;
    }

    /// <summary>
    /// Counts one failure, such as a wrong code, of the shopper a key names
    /// (<see cref="ClientNetworkKey.ForShopperOrSharedNetwork(HttpContext, string, bool)"/>), and of a network every visitor
    /// may share.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <param name="policyName">The policy of one shopper.</param>
    /// <param name="sharedNetworkPolicyName">The policy of a network that every visitor may share.</param>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task RecordFailureForShopperAndSharedNetworkAsync(
        this IAttemptLimiter limiter,
        string policyName,
        string sharedNetworkPolicyName,
        string key,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limiter);
        ArgumentException.ThrowIfNullOrEmpty(key);

        if (ClientNetworkKey.GetShopper(key) is { } shopperKey)
        {
            await limiter.RecordFailureAsync(policyName, shopperKey, cancellationToken);
        }

        if (ClientNetworkKey.GetSharedNetwork(key) is { } networkKey)
        {
            await limiter.RecordFailureAsync(sharedNetworkPolicyName, networkKey, cancellationToken);
        }
    }

    /// <summary>
    /// Whether every visitor may share the request's network: a loopback or private address, or none at all, as from a proxy
    /// that connects over a Unix socket.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    internal static bool IsSharedNetwork(HttpContext httpContext)
        => httpContext?.Connection.RemoteIpAddress is null || ClientNetworkKey.IsUnappliedPrivateProxy(httpContext);
}
