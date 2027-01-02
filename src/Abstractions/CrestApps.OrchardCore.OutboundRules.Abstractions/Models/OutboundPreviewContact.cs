namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// One contact of a campaign that is checked ahead of time.
/// </summary>
public sealed class OutboundPreviewContact
{
    /// <summary>
    /// Gets or sets the name people know the contact by, or nothing when only the number is known.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the contact as the campaign will ask for it, without an attempt key.
    /// </summary>
    public OutboundContactRequest Request { get; set; }
}
