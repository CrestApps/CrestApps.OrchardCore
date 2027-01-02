using CrestApps.OrchardCore.TimeTracker.Models;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;

/// <summary>
/// The page of one time approval.
/// </summary>
public class TimeApprovalDisplayViewModel
{
    /// <summary>
    /// Gets or sets the approval.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets the page's cards, built by the display drivers of the approval.
    /// </summary>
    public IShape Shape { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may submit it: it is their own and open.
    /// </summary>
    public bool CanSubmit { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may recall it.
    /// </summary>
    public bool CanRecall { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may post it again.
    /// </summary>
    public bool CanPost { get; set; }

    /// <summary>
    /// Gets or sets the page where its approvers decide, while it waits for them.
    /// </summary>
    public string RequestUrl { get; set; }
}
