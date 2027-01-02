using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// What the rules say at this moment about one contact of a campaign.
/// </summary>
public class OutboundPreviewContactViewModel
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
    /// Gets or sets the campaign.
    /// </summary>
    public OutboundPreviewSubject Subject { get; set; }

    /// <summary>
    /// Gets or sets the name of the contact, or nothing.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the contact as the campaign will ask for it.
    /// </summary>
    public OutboundContactRequest Request { get; set; }

    /// <summary>
    /// Gets or sets what the rules say.
    /// </summary>
    public OutboundNumberAnswerViewModel Answer { get; set; }
}
