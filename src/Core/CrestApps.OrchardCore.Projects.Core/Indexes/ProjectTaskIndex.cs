using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// Maps a project task to the columns its lists, boards and the schedule need.
/// </summary>
public sealed class ProjectTaskIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the project.</summary>
    public string ProjectId { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets the number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the assignee.</summary>
    public string AssigneeUserId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets whether it is a milestone.</summary>
    public bool IsMilestone { get; set; }

    /// <summary>Gets or sets the order of the task in its project.</summary>
    public int SortOrder { get; set; }

    /// <summary>Gets or sets the scheduled start, in UTC.</summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>Gets or sets the scheduled finish, in UTC.</summary>
    public DateTime? FinishUtc { get; set; }
}
