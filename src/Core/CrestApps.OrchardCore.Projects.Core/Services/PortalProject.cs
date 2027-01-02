using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// A project as its customer sees it in the portal.
/// </summary>
public sealed class PortalProject
{
    /// <summary>Gets or sets the project's id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets its number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets its status.</summary>
    public ProjectStatus Status { get; set; }

    /// <summary>Gets or sets the day it starts.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the day it should end.</summary>
    public DateOnly? TargetEndDate { get; set; }

    /// <summary>Gets or sets a value indicating whether the user may approve or reject its change orders.</summary>
    public bool CanDecideChangeOrders { get; set; }

    /// <summary>Gets or sets its milestones.</summary>
    public IReadOnlyList<PortalMilestone> Milestones { get; set; } = [];

    /// <summary>Gets or sets its change orders sent for approval and after.</summary>
    public IReadOnlyList<PortalChangeOrder> ChangeOrders { get; set; } = [];
}
