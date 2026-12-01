using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;

namespace CrestApps.OrchardCore.AgenticCommerce.Endpoints;

/// <summary>
/// The one limit on completing an agent's checkout, whatever the binding. Completing charges the payment credential. REST
/// routes are tagged with the <c>agent-checkout-complete</c> request group, but MCP and A2A carry every operation on one
/// route, tagged with the far looser <c>agent-checkout</c>. Each completion therefore also counts against the
/// <see cref="AgenticCommerceAttemptPolicies.CheckoutComplete"/> attempt policy, shared by REST, MCP and A2A,
/// so changing transport gets no fresh budget, with or without Orchard Core's Rate Limits feature.
/// </summary>
internal static class AgentCompletionLimit
{
    /// <summary>
    /// Counts a completion and says whether it may go ahead.
    /// </summary>
    /// <param name="limiter">The attempt limiter.</param>
    /// <param name="request">The signed-in request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task<AttemptLimitResult> AcquireAsync(IAttemptLimiter limiter, AgentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limiter);
        ArgumentNullException.ThrowIfNull(request);

        return limiter.AcquireAsync(AgenticCommerceAttemptPolicies.CheckoutComplete, GetKey(request), cancellationToken);
    }

    // Per network, as the REST request group counts; a request whose address is unknown counts against its platform.
    internal static string GetKey(AgentRequest request)
    {
        var network = ClientNetworkKey.FromAddress(request.Context?.ClientAddress);

        return string.Equals(network, ClientNetworkKey.Unknown, StringComparison.Ordinal)
            ? ClientNetworkKey.ForAgentPlatform(request.Context?.PlatformId ?? request.Platform?.ItemId)
            : network;
    }
}
