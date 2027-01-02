using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// What differs between the decision and its confirmation.
/// </summary>
public sealed record OutboundConfirmOptions
{
    /// <summary>
    /// Gets the number that is shown after all, when a path chooses it at the last moment.
    /// </summary>
    public PhoneNumber CallerId { get; init; }

    /// <summary>
    /// Gets the part the leg will have in the attempt, one of <see cref="OutboundLegRoles"/>.
    /// </summary>
    public string LegRole { get; init; } = OutboundLegRoles.Destination;

    /// <summary>
    /// Gets a value indicating whether the same attempt may be made once more, such as when a call is rung again after
    /// its answer got lost. Otherwise an attempt that was made is refused.
    /// </summary>
    public bool IsRepeat { get; init; }
}
