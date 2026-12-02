namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Who asks the agent checkout for something, through which protocol.
/// </summary>
public sealed class AgentCheckoutContext
{
    /// <summary>
    /// Gets or sets the agent platform's id.
    /// </summary>
    public string PlatformId { get; set; }

    /// <summary>
    /// Gets or sets the protocol, one of <see cref="AgenticCommerceConstants.Protocols"/>.
    /// </summary>
    public string Protocol { get; set; }

    /// <summary>
    /// Gets or sets the protocol version agreed for this request.
    /// </summary>
    public string ProtocolVersion { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the platform is testing, where only test credentials pay.
    /// </summary>
    public bool TestMode { get; set; }

    /// <summary>
    /// Gets or sets the payment handlers the platform may pay through, by name; empty allows all.
    /// </summary>
    public IReadOnlyCollection<string> AllowedPaymentHandlers { get; set; } = [];

    /// <summary>
    /// Gets or sets the user a linked account belongs to, when the agent buys as a signed-in buyer.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the address of the request's client, for rate limits on discount codes.
    /// </summary>
    public string ClientAddress { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the agent said, when making a checkout, that it can run 3-D Secure with
    /// the buyer itself and send back the result (ACP's <c>3ds</c> intervention). It is kept with the new checkout.
    /// </summary>
    public bool RunsThreeDSecure { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the request does nothing but this agent call, so the checkout service may
    /// commit its unit of work: true for the protocol endpoints. A new checkout is then counted and made under the
    /// platform's lock and committed before the lock is let go, so parallel requests can't open more than the platform
    /// may. A caller in the middle of a unit of work of its own, such as the store assistant's tool, leaves it false: the
    /// checkout joins that unit of work, since a commit would detach what the caller loaded, and only the count before
    /// the pricing holds it to the allowance.
    /// </summary>
    public bool OwnsUnitOfWork { get; set; }

    /// <summary>
    /// Gets or sets protocol data kept with a new checkout, such as where a UCP platform's order updates go.
    /// </summary>
    public IDictionary<string, string> Properties { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Returns a value of <see cref="Properties"/>, or <see langword="null"/>.
    /// </summary>
    /// <param name="name">The value's name.</param>
    public string GetProperty(string name)
        => Properties is not null && Properties.TryGetValue(name, out var value) ? value : null;

    /// <summary>
    /// Returns who the limits on discount codes and declined cards count for this request. Every request of an agent
    /// platform's buyers comes from the platform's servers (over MCP or A2A with no address at all), so they count per
    /// buyer of that platform: one platform can't use up another's tries, and one buyer's declines or wrong codes don't
    /// stop every buyer of the platform. The platform as a whole has its own, much higher limits. With no platform known,
    /// the request's address.
    /// </summary>
    /// <param name="buyerKey">What names the buyer, such as the agent checkout's id.</param>
    public string GetClientKey(string buyerKey)
        => !string.IsNullOrEmpty(PlatformId)
            ? global::CrestApps.OrchardCore.Core.Throttling.ClientNetworkKey.ForAgentBuyer(GetLimitPlatformId(), buyerKey)
            : ClientAddress;

    /// <summary>
    /// Returns the platform the per-platform limits count by: a registered platform's id. An unregistered UCP platform's
    /// id hashes its profile's address, which the caller chooses, so a new path would be a new platform with fresh budgets.
    /// Every unregistered platform of one origin counts as one (<see cref="AgentPlatformAddress.GetOriginKey"/>), and one
    /// whose profile address isn't known counts with every other unregistered platform.
    /// </summary>
    public string GetLimitPlatformId()
        => GetLimitPlatformId(PlatformId, GetProperty(global::CrestApps.OrchardCore.AgenticCommerce.Core.Models.AgentCheckout.ProfileUrlProperty));

    /// <summary>
    /// Returns the platform the per-platform limits count by (<see cref="GetLimitPlatformId()"/>).
    /// </summary>
    /// <param name="platformId">The platform's id.</param>
    /// <param name="profileUrl">The address of the profile an unregistered platform signed in with.</param>
    public static string GetLimitPlatformId(string platformId, string profileUrl)
    {
        const string prefix = global::CrestApps.OrchardCore.AgenticCommerce.Core.Models.AgentPlatform.UnregisteredIdPrefix;

        if (string.IsNullOrEmpty(platformId) || !platformId.StartsWith(prefix, StringComparison.Ordinal))
        {
            return platformId;
        }

        return AgentPlatformAddress.GetOriginKey(profileUrl) is { } origin
            ? prefix + "origin:" + origin
            : prefix;
    }

    /// <summary>
    /// Gets or sets the platform's published profile, when its protocol has one (UCP): the keys its signatures and
    /// payment mandates are checked with.
    /// </summary>
    public System.Text.Json.Nodes.JsonObject PlatformProfile { get; set; }
}
