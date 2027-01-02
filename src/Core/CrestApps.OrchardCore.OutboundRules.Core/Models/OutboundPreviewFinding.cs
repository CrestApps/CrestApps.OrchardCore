using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// A contact of a campaign that couldn't be reached at the moment of the check.
/// </summary>
public sealed class OutboundPreviewFinding
{
    /// <summary>
    /// Gets or sets the place of the contact in the check, which names it in an address instead of its number.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// Gets or sets the name of the contact, or nothing.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the contact as the campaign will ask for it.
    /// </summary>
    public OutboundContactRequest Request { get; set; }

    /// <summary>
    /// Gets or sets what the rules said.
    /// </summary>
    public OutboundOutcome Outcome { get; set; }

    /// <summary>
    /// Gets or sets the deciding reason.
    /// </summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets when the contact can first be reached (UTC), or nothing when waiting doesn't help.
    /// </summary>
    public DateTime? FirstAllowedUtc { get; set; }
}
