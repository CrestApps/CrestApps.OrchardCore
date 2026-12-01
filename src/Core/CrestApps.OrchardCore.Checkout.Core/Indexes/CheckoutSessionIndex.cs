using CrestApps.OrchardCore.Checkout;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Checkout.Core.Indexes;

/// <summary>
/// The queryable projection of a <see cref="CheckoutSession"/>.
/// </summary>
public sealed class CheckoutSessionIndex : MapIndex
{
    /// <summary>
    /// The checkout session id.
    /// </summary>
    public string SessionId { get; set; }

    /// <summary>
    /// The kind of thing being purchased.
    /// </summary>
    public string ReferenceType { get; set; }

    /// <summary>
    /// The identifier of the thing being purchased.
    /// </summary>
    public string ReferenceId { get; set; }

    /// <summary>
    /// The optional secondary identifier of the thing being purchased.
    /// </summary>
    public string ReferenceVersionId { get; set; }

    /// <summary>
    /// The owning user id, when the session belongs to an authenticated user.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// The lifecycle state of the checkout.
    /// </summary>
    public CheckoutSessionStatus Status { get; set; }

    /// <summary>
    /// The UTC time the session was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// The UTC time the session was last modified.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// The UTC time the session completed, when applicable.
    /// </summary>
    public DateTime? CompletedUtc { get; set; }

    /// <summary>
    /// A hash of the network the checkout's payment was begun from (<see cref="CheckoutSessionIndexProvider.HashNetwork(string)"/>),
    /// so the card-testing protection can find the live checkouts of a network it just blocked. Empty for a checkout that
    /// began no payment, and for one begun through a proxy every buyer shares, which is never blocked as a network.
    /// </summary>
    public string ClientNetworkHash { get; set; }

    /// <summary>
    /// A hash of the agent platform whose buyer began the checkout's payment (<see cref="CheckoutSessionIndexProvider.HashNetwork(string)"/>
    /// of the platform's key), so the card-testing protection can find the live checkouts of every buyer of a platform it
    /// just blocked. Empty for a checkout no agent platform began.
    /// </summary>
    public string ClientPlatformHash { get; set; }
}
