using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Drivers;

/// <summary>
/// A change order's row of the list.
/// </summary>
public class ChangeOrderSummaryViewModel
{
    /// <summary>Gets or sets the change order.</summary>
    public ChangeOrder ChangeOrder { get; set; }

    /// <summary>Gets or sets whether its amount is shown.</summary>
    public bool ShowAmount { get; set; }

    /// <summary>Gets or sets why the viewer can't decide it now, or <see langword="null"/>.</summary>
    public string DecisionBlocker { get; set; }

    /// <summary>Gets or sets whether the viewer may approve or reject it now.</summary>
    public bool CanDecide { get; set; }

    /// <summary>Gets or sets whether it is a draft that can be submitted: its project is neither closed nor cancelled.</summary>
    public bool CanSubmit { get; set; }
}
