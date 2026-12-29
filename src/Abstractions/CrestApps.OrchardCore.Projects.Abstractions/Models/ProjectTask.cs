using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A task of a project, or a milestone (a task of no duration). Each task is its own record, so two people can change
/// two tasks of a project at the same time; its dates come from the schedule, worked out under the project's lock.
/// </summary>
public sealed class ProjectTask : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the project.
    /// </summary>
    public string ProjectId { get; set; }

    /// <summary>
    /// Gets or sets the phase the task sits directly in, or <see langword="null"/>.
    /// </summary>
    public string PhaseId { get; set; }

    /// <summary>
    /// Gets or sets the number, such as T-00042, given when the task is created.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets what the task is about.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the order among the tasks of the project, for lists.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets where the task stands.
    /// </summary>
    public ProjectTaskStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the user the task is assigned to, or <see langword="null"/>.
    /// </summary>
    public string AssigneeUserId { get; set; }

    /// <summary>
    /// Gets or sets the work role the task needs, the demand resource planning fills when nobody is assigned yet.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the skills the task needs, by id.
    /// </summary>
    public List<string> SkillRequirements { get; set; } = [];

    /// <summary>
    /// Gets or sets how long the task takes on the project calendar, in working minutes; 0 makes it a milestone.
    /// </summary>
    public int DurationMinutes { get; set; }

    /// <summary>
    /// Gets or sets the effort the task is estimated to take, in minutes.
    /// </summary>
    public int EstimateMinutes { get; set; }

    /// <summary>
    /// Gets or sets the effort still to do, in minutes.
    /// </summary>
    public int RemainingMinutes { get; set; }

    /// <summary>
    /// Gets or sets the effort that was still to do when the task was completed, in minutes, which it has again when it is
    /// reopened; <see langword="null"/> while it isn't completed.
    /// </summary>
    public int? RemainingWhenCompletedMinutes { get; set; }

    /// <summary>
    /// Gets or sets the tasks this one depends on.
    /// </summary>
    public List<ProjectTaskDependency> Dependencies { get; set; } = [];

    /// <summary>
    /// Gets or sets the start the task is pinned to, in UTC, or <see langword="null"/>. A pinned task starts there even
    /// when its predecessors would have it start later; the schedule flags that (plan M11 D rule 1).
    /// </summary>
    public DateTime? PinnedStartUtc { get; set; }

    /// <summary>
    /// Gets or sets whether a milestone, once achieved, makes billable the agreement milestone that names it.
    /// </summary>
    public bool BillingTrigger { get; set; }

    /// <summary>
    /// Gets or sets when the milestone was achieved, in UTC.
    /// </summary>
    public DateTime? AchievedUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the milestone was achieved before and then reopened, so what hears of an achievement once (the
    /// workflows, the webhooks) isn't told again when it is achieved for good.
    /// </summary>
    public bool WasAchievedBefore { get; set; }

    /// <summary>
    /// Gets or sets when the task was completed, in UTC.
    /// </summary>
    public DateTime? CompletedUtc { get; set; }

    /// <summary>
    /// Gets or sets the scheduled start, in UTC, from the last recalculation.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the scheduled finish, in UTC, from the last recalculation.
    /// </summary>
    public DateTime? FinishUtc { get; set; }

    /// <summary>
    /// Gets or sets how far the task can slip without moving the end of the project, in working minutes.
    /// </summary>
    public int TotalSlackMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the task is on the critical path.
    /// </summary>
    public bool Critical { get; set; }

    /// <summary>
    /// Gets or sets whether the task is pinned earlier than its predecessors allow.
    /// </summary>
    public bool PinConflict { get; set; }

    /// <summary>
    /// Gets whether the task is a milestone: it takes no time.
    /// </summary>
    public bool IsMilestone => DurationMinutes == 0;

    /// <summary>
    /// Gets how much of the task is done, in percent, from its effort: done when completed, else the share of the
    /// estimate no longer remaining.
    /// </summary>
    public int PercentComplete => Status == ProjectTaskStatus.Completed
        ? 100
        : EstimateMinutes <= 0 ? 0 : Math.Clamp((int)Math.Round(100m * (EstimateMinutes - RemainingMinutes) / EstimateMinutes, MidpointRounding.AwayFromZero), 0, 99);

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}

/// <summary>
/// A link from a task to one it depends on.
/// </summary>
public sealed class ProjectTaskDependency
{
    /// <summary>
    /// Gets or sets the task this one depends on.
    /// </summary>
    public string PredecessorTaskId { get; set; }

    /// <summary>
    /// Gets or sets how the two tasks are linked.
    /// </summary>
    public ProjectDependencyType Type { get; set; }

    /// <summary>
    /// Gets or sets the lag, in working minutes; negative is a lead.
    /// </summary>
    public int LagMinutes { get; set; }
}

/// <summary>
/// How a task depends on another.
/// </summary>
public enum ProjectDependencyType
{
    /// <summary>The task starts after the other finishes (FS).</summary>
    FinishToStart,

    /// <summary>The task starts after the other starts (SS).</summary>
    StartToStart,

    /// <summary>The task finishes after the other finishes (FF).</summary>
    FinishToFinish,

    /// <summary>The task finishes after the other starts (SF).</summary>
    StartToFinish,
}

/// <summary>
/// Where a task stands. NotStarted → InProgress → Completed; Blocked and Cancelled from any open status.
/// </summary>
public enum ProjectTaskStatus
{
    /// <summary>Not started.</summary>
    NotStarted,

    /// <summary>Being worked on.</summary>
    InProgress,

    /// <summary>Waiting on something.</summary>
    Blocked,

    /// <summary>Done.</summary>
    Completed,

    /// <summary>Not to be done.</summary>
    Cancelled,
}
