namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A task of a template.
/// </summary>
public sealed class ProjectTemplateTask
{
    /// <summary>
    /// Gets or sets the id, unique within the template; dependencies name it.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the phase, by its id in the template.
    /// </summary>
    public string PhaseId { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets what the task is about.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the work role the task needs.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets how long it takes on the calendar, in working minutes; 0 makes it a milestone.
    /// </summary>
    public int DurationMinutes { get; set; }

    /// <summary>
    /// Gets or sets the effort it is estimated to take, in minutes.
    /// </summary>
    public int EstimateMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the milestone triggers billing once achieved.
    /// </summary>
    public bool BillingTrigger { get; set; }

    /// <summary>
    /// Gets or sets the template tasks it depends on; <see cref="ProjectTaskDependency.PredecessorTaskId"/> holds the
    /// template task's id.
    /// </summary>
    public List<ProjectTaskDependency> Dependencies { get; set; } = [];
}
