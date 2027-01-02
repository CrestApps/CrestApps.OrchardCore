using CrestApps.OrchardCore.Projects.Models;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The page of a project.
/// </summary>
public class ProjectPageViewModel
{
    /// <summary>Gets or sets the project.</summary>
    public Project Project { get; set; }

    /// <summary>Gets or sets the tab shown.</summary>
    public string Tab { get; set; }

    /// <summary>Gets or sets the tasks.</summary>
    public IReadOnlyList<ProjectTask> Tasks { get; set; } = [];

    /// <summary>Gets or sets the rows of the task list.</summary>
    public AdminListContext TaskList { get; set; }

    /// <summary>Gets or sets the account's name.</summary>
    public string AccountName { get; set; }

    /// <summary>Gets or sets the type's name.</summary>
    public string TypeName { get; set; }

    /// <summary>Gets or sets the names of the people on the project, by user id.</summary>
    public IReadOnlyDictionary<string, string> UserNames { get; set; } = new Dictionary<string, string>();

    /// <summary>Gets or sets whether the viewer may change the project.</summary>
    public bool CanEdit { get; set; }

    /// <summary>Gets or sets whether the viewer may see its money.</summary>
    public bool CanViewFinancials { get; set; }

    /// <summary>Gets or sets the statuses the project may move to.</summary>
    public IReadOnlyList<ProjectStatus> NextStatuses { get; set; } = [];

    /// <summary>Gets or sets what keeps it from closing.</summary>
    public IReadOnlyList<ProjectCloseBlocker> CloseBlockers { get; set; } = [];

    /// <summary>Gets or sets the sections other features add to the page, by tab.</summary>
    public IReadOnlyList<ProjectPageSection> Sections { get; set; } = [];

    /// <summary>Gets or sets the budget against the actuals, for those who may see the money.</summary>
    public ProjectBudgetSummary Budget { get; set; }

    /// <summary>Gets or sets the rows of the change order list.</summary>
    public AdminListContext ChangeOrderList { get; set; }

    /// <summary>Gets or sets whether the viewer may approve change orders.</summary>
    public bool CanApproveChangeOrders { get; set; }
}
