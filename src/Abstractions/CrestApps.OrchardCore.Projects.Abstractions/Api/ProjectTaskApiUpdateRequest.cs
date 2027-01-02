namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The body of <c>PATCH api/projects/v1/projects/{projectId}/tasks/{taskId}</c>. A value left out (null) is kept; an
/// empty text clears an optional value. The status changes through the status endpoint.
/// </summary>
public sealed class ProjectTaskApiUpdateRequest
{
    public string Title { get; set; }

    public string Description { get; set; }

    public string PhaseId { get; set; }

    public string AssigneeUserId { get; set; }

    public string WorkRoleId { get; set; }

    public List<string> SkillRequirements { get; set; }

    public int? DurationMinutes { get; set; }

    public int? EstimateMinutes { get; set; }

    public int? RemainingMinutes { get; set; }

    public bool? BillingTrigger { get; set; }

    public string PinnedStart { get; set; }

    /// <summary>
    /// Gets or sets the tasks this one depends on; replaces them when given.
    /// </summary>
    public List<ProjectTaskApiDependency> Dependencies { get; set; }

    public int? Order { get; set; }
}
