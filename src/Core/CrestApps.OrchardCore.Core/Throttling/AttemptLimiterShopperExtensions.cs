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
}
