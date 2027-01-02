using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// A task or milestone of a project as the projects API and the <c>project.*</c> webhooks give it.
/// </summary>
public sealed class ProjectTaskApiModel
{
    public string Id { get; init; }

    public string ProjectId { get; init; }

    public string PhaseId { get; init; }

    public string Number { get; init; }

    public string Title { get; init; }

    public string Description { get; init; }

    public int Order { get; init; }

    /// <summary>
    /// Gets the status: NotStarted, InProgress, Blocked, Completed or Cancelled.
    /// </summary>
    public string Status { get; init; }

    public string AssigneeUserId { get; init; }

    public string WorkRoleId { get; init; }

    public IReadOnlyList<string> SkillRequirements { get; init; } = [];

    public bool IsMilestone { get; init; }

    public bool BillingTrigger { get; init; }

    public int DurationMinutes { get; init; }

    public int EstimateMinutes { get; init; }

    public int RemainingMinutes { get; init; }

    public int PercentComplete { get; init; }

    public IReadOnlyList<ProjectTaskApiDependency> Dependencies { get; init; } = [];

    public DateTime? PinnedStartUtc { get; init; }

    public DateTime? StartUtc { get; init; }

    public DateTime? FinishUtc { get; init; }

    public int TotalSlackMinutes { get; init; }

    public bool Critical { get; init; }

    public bool PinConflict { get; init; }

    public DateTime? AchievedUtc { get; init; }

    public DateTime? CompletedUtc { get; init; }

    public DateTime CreatedUtc { get; init; }

    public DateTime? ModifiedUtc { get; init; }

    /// <summary>
    /// Builds the model of a task.
    /// </summary>
    /// <param name="task">The task.</param>
    /// <returns>The model.</returns>
    public static ProjectTaskApiModel From(ProjectTask task)
    {
        ArgumentNullException.ThrowIfNull(task);

        return new ProjectTaskApiModel
        {
            Id = task.ItemId,
            ProjectId = task.ProjectId,
            PhaseId = task.PhaseId,
            Number = task.Number,
            Title = task.Title,
            Description = task.Description,
            Order = task.Order,
            Status = task.Status.ToString(),
            AssigneeUserId = task.AssigneeUserId,
            WorkRoleId = task.WorkRoleId,
            SkillRequirements = [.. task.SkillRequirements ?? []],
            IsMilestone = task.IsMilestone,
            BillingTrigger = task.BillingTrigger,
            DurationMinutes = task.DurationMinutes,
            EstimateMinutes = task.EstimateMinutes,
            RemainingMinutes = task.RemainingMinutes,
            PercentComplete = task.PercentComplete,
            Dependencies = [.. (task.Dependencies ?? []).Select(dependency => new ProjectTaskApiDependency
            {
                PredecessorTaskId = dependency.PredecessorTaskId,
                Type = dependency.Type.ToString(),
                LagMinutes = dependency.LagMinutes,
            })],
            PinnedStartUtc = task.PinnedStartUtc,
            StartUtc = task.StartUtc,
            FinishUtc = task.FinishUtc,
            TotalSlackMinutes = task.TotalSlackMinutes,
            Critical = task.Critical,
            PinConflict = task.PinConflict,
            AchievedUtc = task.AchievedUtc,
            CompletedUtc = task.CompletedUtc,
            CreatedUtc = task.CreatedUtc,
            ModifiedUtc = task.ModifiedUtc,
        };
    }
}
