namespace CrestApps.OrchardCore.AgenticCommerce;

/// <summary>
/// The attempt policies of agentic commerce, always on, whether or not Orchard Core's Rate Limits feature is enabled.
/// </summary>
public static class AgenticCommerceAttemptPolicies
{
    /// <summary>
    /// Completing an agent's checkout over any binding (REST, MCP or A2A), which charges the payment credential: 30 per 5
    /// minutes per network. MCP and A2A carry every operation on one route, so the <c>agent-checkout-complete</c> request
    /// group alone can't hold them to it.
    /// </summary>
    public const string CheckoutComplete = "agent-checkout-complete";
}
