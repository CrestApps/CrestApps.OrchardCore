using CrestApps.OrchardCore.OutboundRules.Core.Models;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// A contact in the list of those a campaign can't reach.
/// </summary>
public sealed class OutboundPreviewEntry
{
    /// <summary>
    /// Gets or sets the kind of campaign.
    /// </summary>
    public string SourceKey { get; set; }

    /// <summary>
    /// Gets or sets the id of the campaign.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the contact.
    /// </summary>
    public OutboundPreviewFinding Finding { get; set; }
}
