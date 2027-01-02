namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// Some of the contacts of a campaign.
/// </summary>
public sealed class OutboundPreviewPage
{
    /// <summary>
    /// Gets or sets the contacts.
    /// </summary>
    public IReadOnlyList<OutboundPreviewContact> Contacts { get; set; } = [];

    /// <summary>
    /// Gets or sets where the next page starts, or nothing when this is the last one.
    /// </summary>
    public string NextCursor { get; set; }

    /// <summary>
    /// Gets or sets why the contacts can't be listed, in the words of a person who manages the campaign, or nothing.
    /// </summary>
    public string Problem { get; set; }
}
