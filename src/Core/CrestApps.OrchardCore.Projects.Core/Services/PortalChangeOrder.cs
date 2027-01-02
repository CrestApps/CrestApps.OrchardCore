using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// A change order of a project, as its customer sees it: the scope and effort it changes, not its budget amount.
/// </summary>
public sealed class PortalChangeOrder
{
    /// <summary>Gets or sets its id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets its number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets its title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets what it changes.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets a value indicating whether the user may approve or reject it now.</summary>
    public bool CanDecide { get; set; }

    /// <summary>Gets or sets the hours of work it adds, or takes away when negative.</summary>
    public decimal EffortDeltaHours { get; set; }

    /// <summary>Gets or sets where it stands.</summary>
    public ChangeOrderStatus Status { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it is still being reviewed, so it can't be approved or rejected here now.
    /// </summary>
    public bool WaitingForReview { get; set; }

    /// <summary>Gets or sets when it was sent for approval, in UTC.</summary>
    public DateTime? SubmittedUtc { get; set; }

    /// <summary>Gets or sets when it was decided, in UTC.</summary>
    public DateTime? DecidedUtc { get; set; }
}
