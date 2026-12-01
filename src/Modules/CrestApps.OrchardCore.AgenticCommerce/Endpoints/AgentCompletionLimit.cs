using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.AgenticCommerce.Endpoints;

/// <summary>
/// One limit on completing an agent's checkout per binding. Completing charges the payment credential. The REST complete
/// routes are in the <c>agent-checkout-complete</c> request group, which the store tunes under <b>Tools › Rate Limits</b>.
/// MCP and A2A carry every operation on one route in the far looser <c>agent-checkout</c> group, so a completion over them
/// counts against the <see cref="AgenticCommerceAttemptPolicies.CheckoutComplete"/> attempt policy instead (30 per 5
/// minutes per platform and network by default, tuned under <c>CrestApps_Throttling:AttemptPolicies:agent-checkout-complete</c>).
/// A REST completion is never counted here, so it is limited once.
/// </summary>
internal static class AgentCompletionLimit
{
    /// <summary>
    /// Counts a completion that its route doesn't limit, and says whether it may go ahead.
    /// </summary>
    /// <param name="limiter">The attempt limiter.</param>
    /// <param name="request">The signed-in request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task<AttemptLimitResult> AcquireAsync(IAttemptLimiter limiter, AgentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limiter);
        ArgumentNullException.ThrowIfNull(request);

        return request.CompletionLimitedByRoute
            ? Task.FromResult(AttemptLimitResult.Unlimited)
            : limiter.AcquireAsync(AgenticCommerceAttemptPolicies.CheckoutComplete, GetKey(request), cancellationToken);
    }

    /// <summary>
    /// Whether the request's route is in the <c>agent-checkout-complete</c> request group.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    public static bool IsLimitedByRoute(HttpContext httpContext)
        => httpContext?.GetEndpoint()?.Metadata.GetOrderedMetadata<IRateLimitGroupMetadata>()
            .Any(metadata => metadata.GroupNames?.Contains(AgenticCommerceConstants.RateLimitGroups.CheckoutComplete, StringComparer.OrdinalIgnoreCase) == true) == true;

    // Per platform, and per network within it when the address is known: the address is the platform's server, so a
    // platform's buyers never use up another platform's completions.
    internal static string GetKey(AgentRequest request)
    {
        var platform = ClientNetworkKey.ForAgentPlatform(request.Context?.PlatformId ?? request.Platform?.ItemId);
        var network = ClientNetworkKey.FromAddress(request.Context?.ClientAddress);

        return string.Equals(network, ClientNetworkKey.Unknown, StringComparison.Ordinal)
            ? platform
            : platform + "@" + network;
    }
}
