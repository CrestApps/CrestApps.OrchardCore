namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// Says whether a call in progress may be connected to somebody, with the leg the carrier adapter needs.
/// </summary>
public sealed record OutboundTransferPermission
{
    /// <summary>
    /// Gets the leg to ring, or <see langword="null"/> when the transfer isn't allowed.
    /// </summary>
    public OutboundLeg Leg { get; init; }

    /// <summary>
    /// Gets the code of the reason it isn't allowed, or <see langword="null"/>.
    /// </summary>
    public string ReasonCode { get; init; }

    /// <summary>
    /// Gets the reason as a sentence for the person who transfers, or <see langword="null"/>.
    /// </summary>
    public string Reason { get; init; }

    /// <summary>
    /// Gets whether the transfer may be made.
    /// </summary>
    public bool IsAllowed => Leg is not null;
}
