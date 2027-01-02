namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// The answer given immediately before the carrier: the decision as it stands now, with a permit when the contact may
/// be made.
/// </summary>
public sealed record OutboundConfirmation
{
    /// <summary>
    /// Gets the decision.
    /// </summary>
    public OutboundDecision Decision { get; init; }

    /// <summary>
    /// Gets the permit the carrier adapter needs, or <see langword="null"/> when the contact isn't allowed.
    /// </summary>
    public OutboundPermit Permit { get; init; }

    /// <summary>
    /// Gets whether the contact may be made now.
    /// </summary>
    public bool IsAllowed => Permit is not null;

    /// <summary>
    /// Makes the leg that reaches the permit's number.
    /// </summary>
    /// <param name="role">What the leg is for, an <see cref="OutboundLegRoles"/> value.</param>
    /// <returns>The leg, or <see langword="null"/> when the contact isn't allowed.</returns>
    public OutboundLeg ToLeg(string role = OutboundLegRoles.Destination)
        => Permit is null ? null : OutboundLeg.ToNumber(Permit, role);
}
