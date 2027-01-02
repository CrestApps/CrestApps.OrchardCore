namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// How many contacts of a campaign can first be reached within one hour.
/// </summary>
public sealed class OutboundPreviewHour
{
    /// <summary>
    /// Gets or sets the start of the hour (UTC).
    /// </summary>
    public DateTime StartUtc { get; set; }

    /// <summary>
    /// Gets or sets how many contacts.
    /// </summary>
    public int Count { get; set; }
}
