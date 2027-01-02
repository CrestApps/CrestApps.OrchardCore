namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The body of <c>POST api/projects/v1/projects/{projectId}/tasks</c>: a new task or milestone.
/// </summary>
public sealed class ProjectTaskApiCreateRequest
{
    public string Title { get; set; }

    public string Description { get; set; }

    public string PhaseId { get; set; }

    public string AssigneeUserId { get; set; }

    public string WorkRoleId { get; set; }

    public List<string> SkillRequirements { get; set; }

    /// <summary>
    /// Gets or sets whether the task is a milestone: it takes no time.
    /// </summary>
    public bool Milestone { get; set; }

    /// <summary>
    /// Gets or sets how long the task takes on the project calendar, in working minutes; 480 when left out.
    /// </summary>
    public int? DurationMinutes { get; set; }

    /// <summary>
    /// Gets or sets the effort the task is estimated to take, in minutes; the duration when left out.
    /// </summary>
    public int? EstimateMinutes { get; set; }

    public bool BillingTrigger { get; set; }

    /// <summary>
    /// Gets or sets the start the task is pinned to, as an ISO 8601 time.
    /// </summary>
    public string PinnedStart { get; set; }

    public List<ProjectTaskApiDependency> Dependencies { get; set; }

    public int? Order { get; set; }
}
