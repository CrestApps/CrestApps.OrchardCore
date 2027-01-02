using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// What the rules say about the contacts of a campaign.
/// </summary>
public class OutboundPreviewViewModel
{
    /// <summary>
    /// Gets or sets which contacts are listed.
    /// </summary>
    public OutboundPreviewListOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets the kind of campaign.
    /// </summary>
    [BindNever]
    public string SourceKey { get; set; }

    /// <summary>
    /// Gets or sets the id of the campaign.
    /// </summary>
    [BindNever]
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the campaign.
    /// </summary>
    [BindNever]
    public OutboundPreviewSubject Subject { get; set; }

    /// <summary>
    /// Gets or sets the check, or nothing when none was made.
    /// </summary>
    [BindNever]
    public OutboundPreview Preview { get; set; }

    /// <summary>
    /// Gets or sets the contacts that can't be reached.
    /// </summary>
    [BindNever]
    public AdminListContext<OutboundPreviewEntry> List { get; set; }
}
