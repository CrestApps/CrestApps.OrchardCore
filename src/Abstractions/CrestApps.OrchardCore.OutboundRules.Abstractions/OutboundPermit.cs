using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// The permission to make one contact, which every carrier adapter needs. Only the gate can issue one. It names the
/// channel and the number, ends after a short time, and works once for each part a leg has in the attempt: the adapter
/// hands it to <see cref="Services.IOutboundLegGuard"/> before it calls the carrier.
/// </summary>
public sealed class OutboundPermit
{
    internal OutboundPermit(
        string id,
        string decisionId,
        string attemptKey,
        string channel,
        PhoneNumber destination,
        PhoneNumber callerId,
        IReadOnlyList<PhoneNumber> permittedCallerIds,
        IReadOnlyList<OutboundObligation> obligations,
        DateTime issuedUtc,
        DateTime expiresUtc)
    {
        Id = id;
        DecisionId = decisionId;
        AttemptKey = attemptKey;
        Channel = channel;
        Destination = destination;
        CallerId = callerId;
        PermittedCallerIds = permittedCallerIds;
        Obligations = obligations;
        IssuedUtc = issuedUtc;
        ExpiresUtc = expiresUtc;
    }

    /// <summary>
    /// Gets the permit's id.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the id of the stored decision it comes from.
    /// </summary>
    public string DecisionId { get; }

    /// <summary>
    /// Gets the key of the attempt.
    /// </summary>
    public string AttemptKey { get; }

    /// <summary>
    /// Gets the channel it is for.
    /// </summary>
    public string Channel { get; }

    /// <summary>
    /// Gets the number it is for.
    /// </summary>
    public PhoneNumber Destination { get; }

    /// <summary>
    /// Gets the number to show, or the default value for the carrier's default.
    /// </summary>
    public PhoneNumber CallerId { get; }

    /// <summary>
    /// Gets the numbers that may be shown; empty when no rule limits them.
    /// </summary>
    public IReadOnlyList<PhoneNumber> PermittedCallerIds { get; }

    /// <summary>
    /// Gets the duties that come with it.
    /// </summary>
    public IReadOnlyList<OutboundObligation> Obligations { get; }

    /// <summary>
    /// Gets when it was issued.
    /// </summary>
    public DateTime IssuedUtc { get; }

    /// <summary>
    /// Gets when it ends.
    /// </summary>
    public DateTime ExpiresUtc { get; }

    /// <summary>
    /// Returns whether the permit asks for a duty.
    /// </summary>
    /// <param name="kind">The duty, one of <see cref="OutboundObligationKinds"/>.</param>
    public bool Requires(string kind)
        => Obligations.Any(obligation => string.Equals(obligation.Kind, kind, StringComparison.Ordinal));
}
