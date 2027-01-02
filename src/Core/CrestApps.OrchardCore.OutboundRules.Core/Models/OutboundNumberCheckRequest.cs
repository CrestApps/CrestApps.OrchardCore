using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// Asks what would happen if a number were contacted now.
/// </summary>
public sealed class OutboundNumberCheckRequest
{
    /// <summary>
    /// Gets or sets the number.
    /// </summary>
    public PhoneNumber Number { get; set; }

    /// <summary>
    /// Gets or sets the number the person would see, when it is known.
    /// </summary>
    public PhoneNumber CallerId { get; set; }

    /// <summary>
    /// Gets or sets the channel: a call or a text.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets what the contact is for.
    /// </summary>
    public string Purpose { get; set; }

    /// <summary>
    /// Gets or sets how the contact is made.
    /// </summary>
    public OutboundTechnology Technology { get; set; } = OutboundTechnology.HumanDialed;
}
