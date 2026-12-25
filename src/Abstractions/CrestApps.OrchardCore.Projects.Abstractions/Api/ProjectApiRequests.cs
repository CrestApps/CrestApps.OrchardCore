namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The body of <c>POST api/projects/v1/projects</c>: a new project, made from a template when one is named.
/// </summary>
public sealed class ProjectApiCreateRequest
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string TypeId { get; set; }

    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the day the work starts, as yyyy-MM-dd; today in the site's time zone when empty.
    /// </summary>
    public string StartDate { get; set; }

    /// <summary>
    /// Gets or sets the day the work should be done by, as yyyy-MM-dd.
    /// </summary>
    public string TargetEndDate { get; set; }

    public string HoursScheduleId { get; set; }

    /// <summary>
    /// Gets or sets the user who manages the project; the caller when empty.
    /// </summary>
    public string ManagerUserId { get; set; }

    public List<ProjectApiMember> Team { get; set; }

    public string AgreementId { get; set; }

    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how the project is billed: TimeAndMaterials, FixedPrice, Retainer or NonBillable.
    /// </summary>
    public string BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets the template the project is made from, with its phases, tasks and budget (Project Templates).
    /// </summary>
    public string TemplateId { get; set; }
}

/// <summary>
/// The body of <c>PATCH api/projects/v1/projects/{projectId}</c>. A value left out (null) is kept; an empty text clears
/// an optional value. A status goes through the project's life cycle, and Closed takes the close checks.
/// </summary>
public sealed class ProjectApiUpdateRequest
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string TypeId { get; set; }

    public string AccountId { get; set; }

    public string StartDate { get; set; }

    public string TargetEndDate { get; set; }

    public string HoursScheduleId { get; set; }

    public string ManagerUserId { get; set; }

    /// <summary>
    /// Gets or sets the people on the project; replaces the team when given.
    /// </summary>
    public List<ProjectApiMember> Team { get; set; }

    public string AgreementId { get; set; }

    public string Currency { get; set; }

    public string BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets the health: Green, Amber or Red.
    /// </summary>
    public string Health { get; set; }

    public string HealthComment { get; set; }

    /// <summary>
    /// Gets or sets the status to move to: Planning, Active, OnHold, Completed, Closed or Cancelled.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets why a project closes although something keeps it from closing.
    /// </summary>
    public string CloseOverrideReason { get; set; }
}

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

/// <summary>
/// The body of <c>POST api/projects/v1/projects/{projectId}/tasks/{taskId}/status</c>.
/// </summary>
public sealed class ProjectTaskApiStatusRequest
{
    /// <summary>
    /// Gets or sets the status: NotStarted, InProgress, Blocked, Completed or Cancelled.
    /// </summary>
    public string Status { get; set; }
}
