namespace CrestApps.OrchardCore.Checkout.Models;

/// <summary>
/// Who is paying, as the card-testing protection counts them: the network the payment was begun from, stored on the
/// checkout when a payment begins, so a decline reported later (by a webhook or the reconciliation sweep) is counted
/// against the same network.
/// </summary>
public sealed class CheckoutClientInfo
{
    /// <summary>
    /// Gets or sets the client's network key: its IPv4 address, or the /64 of its IPv6 address. Never shown to anyone.
    /// </summary>
    public string NetworkKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="NetworkKey"/> is the private address of a proxy every buyer
    /// shares: the request that began the payment still carried <c>X-Forwarded-For</c> and came from a loopback or private
    /// address, so no one applied the forwarded address. Declines are then neither counted nor blocked per network (the
    /// customer, payment, agent platform and store-wide limits still apply), so five bad cards can't stop card payments for
    /// every buyer of the store. A decline reported later, by a webhook or the sweep, is judged by this value from the begin.
    /// </summary>
    public bool NetworkIsProxy { get; set; }
}
