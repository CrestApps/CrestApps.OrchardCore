using System.Globalization;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// A project as the projects API and the <c>project.*</c> webhooks give it: its ids, values, phases and schedule. The
/// budget is in it only for callers who may see the project's money, and never in a webhook.
/// </summary>
public sealed class ProjectApiModel
{
    public string Id { get; init; }

    public string Number { get; init; }

    public string Name { get; init; }

    public string Description { get; init; }

    public string TypeId { get; init; }

    public string AccountId { get; init; }

    /// <summary>
    /// Gets the status: Planning, Active, OnHold, Completed, Closed or Cancelled.
    /// </summary>
    public string Status { get; init; }

    /// <summary>
    /// Gets the health: Green, Amber or Red.
    /// </summary>
    public string Health { get; init; }

    public string HealthComment { get; init; }

    /// <summary>
    /// Gets the day the work starts, as yyyy-MM-dd.
    /// </summary>
    public string StartDate { get; init; }

    /// <summary>
    /// Gets the day the work should be done by, as yyyy-MM-dd, or <see langword="null"/>.
    /// </summary>
    public string TargetEndDate { get; init; }

    public string HoursScheduleId { get; init; }

    public string ManagerUserId { get; init; }

    public IReadOnlyList<ProjectApiMember> Team { get; init; } = [];

    public string AgreementId { get; init; }

    public string EstimateId { get; init; }

    public string TemplateId { get; init; }

    public string Currency { get; init; }

    /// <summary>
    /// Gets how the project is billed: TimeAndMaterials, FixedPrice, Retainer or NonBillable.
    /// </summary>
    public string BillingMethod { get; init; }

    public IReadOnlyList<ProjectApiPhase> Phases { get; init; } = [];

    public DateTime? ScheduledStartUtc { get; init; }

    public DateTime? ScheduledFinishUtc { get; init; }

    public DateTime? ClosedUtc { get; init; }

    /// <summary>
    /// Gets why the project was closed although something kept it from closing.
    /// </summary>
    public string CloseOverrideReason { get; init; }

    public DateTime CreatedUtc { get; init; }

    public DateTime? ModifiedUtc { get; init; }

    /// <summary>
    /// Gets the budget, for callers who may see the project's money; otherwise <see langword="null"/>.
    /// </summary>
    public ProjectApiBudget Budget { get; init; }

    /// <summary>
    /// Builds the model of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="includeBudget">Whether the budget is in it: only for callers who may see the project's money.</param>
    /// <returns>The model.</returns>
    public static ProjectApiModel From(Project project, bool includeBudget = false)
    {
        ArgumentNullException.ThrowIfNull(project);

        return new ProjectApiModel
        {
            Id = project.ItemId,
            Number = project.Number,
            Name = project.Name,
            Description = project.Description,
            TypeId = project.TypeId,
            AccountId = project.AccountId,
            Status = project.Status.ToString(),
            Health = project.Health.ToString(),
            HealthComment = project.HealthComment,
            StartDate = ProjectApiDates.Format(project.StartDate),
            TargetEndDate = project.TargetEndDate is { } end ? ProjectApiDates.Format(end) : null,
            HoursScheduleId = project.HoursScheduleId,
            ManagerUserId = project.ManagerUserId,
            Team = [.. (project.Team ?? []).Select(member => new ProjectApiMember { UserId = member.UserId, WorkRoleId = member.WorkRoleId })],
            AgreementId = project.AgreementId,
            EstimateId = project.EstimateId,
            TemplateId = project.TemplateId,
            Currency = project.Currency,
            BillingMethod = project.BillingMethod.ToString(),
            Phases = [.. (project.Phases ?? []).OrderBy(phase => phase.Order).Select(phase => new ProjectApiPhase
            {
                Id = phase.Id,
                Name = phase.Name,
                Order = phase.Order,
                ParentPhaseId = phase.ParentPhaseId,
                Completed = phase.Completed,
                StartUtc = phase.StartUtc,
                FinishUtc = phase.FinishUtc,
                EffortMinutes = phase.EffortMinutes,
            })],
            ScheduledStartUtc = project.ScheduledStartUtc,
            ScheduledFinishUtc = project.ScheduledFinishUtc,
            ClosedUtc = project.ClosedUtc,
            CloseOverrideReason = project.CloseOverrideReason,
            CreatedUtc = project.CreatedUtc,
            ModifiedUtc = project.ModifiedUtc,
            Budget = includeBudget ? ProjectApiBudget.From(project) : null,
        };
    }
}

/// <summary>
/// A person on a project.
/// </summary>
public sealed class ProjectApiMember
{
    public string UserId { get; init; }

    public string WorkRoleId { get; init; }
}

/// <summary>
/// A phase of a project, with the dates and effort rolled up from its tasks.
/// </summary>
public sealed class ProjectApiPhase
{
    public string Id { get; init; }

    public string Name { get; init; }

    public int Order { get; init; }

    public string ParentPhaseId { get; init; }

    public bool Completed { get; init; }

    public DateTime? StartUtc { get; init; }

    public DateTime? FinishUtc { get; init; }

    public int EffortMinutes { get; init; }
}

/// <summary>
/// A project's budget, for callers who may see its money.
/// </summary>
public sealed class ProjectApiBudget
{
    public string Currency { get; init; }

    public decimal PlannedHours { get; init; }

    public decimal PlannedAmount { get; init; }

    /// <summary>
    /// Gets the share of the budget, in percent, at which the project raises its budget threshold event; 0 is off.
    /// </summary>
    public int ThresholdPercent { get; init; }

    public IReadOnlyList<ProjectApiBudgetLine> Lines { get; init; } = [];

    /// <summary>
    /// Builds the budget of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <returns>The budget.</returns>
    public static ProjectApiBudget From(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        var lines = project.BudgetLines ?? [];

        return new ProjectApiBudget
        {
            Currency = project.Currency,
            PlannedHours = lines.Sum(line => line.Hours),
            PlannedAmount = lines.Sum(line => line.Amount),
            ThresholdPercent = project.BudgetThresholdPercent,
            Lines = [.. lines.Select(line => new ProjectApiBudgetLine
            {
                Id = line.Id,
                PhaseId = line.PhaseId,
                Category = line.Category.ToString(),
                Description = line.Description,
                Hours = line.Hours,
                Amount = line.Amount,
                ChangeOrderId = line.ChangeOrderId,
            })],
        };
    }
}

/// <summary>
/// A line of a project's budget.
/// </summary>
public sealed class ProjectApiBudgetLine
{
    public string Id { get; init; }

    public string PhaseId { get; init; }

    /// <summary>
    /// Gets what the money is for: Labor, Expense, Material or Other.
    /// </summary>
    public string Category { get; init; }

    public string Description { get; init; }

    public decimal Hours { get; init; }

    public decimal Amount { get; init; }

    public string ChangeOrderId { get; init; }
}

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

/// <summary>
/// A link from a task to one it depends on.
/// </summary>
public sealed class ProjectTaskApiDependency
{
    public string PredecessorTaskId { get; init; }

    /// <summary>
    /// Gets how the two tasks are linked: FinishToStart, StartToStart, FinishToFinish or StartToFinish.
    /// </summary>
    public string Type { get; init; }

    /// <summary>
    /// Gets the lag, in working minutes; negative is a lead.
    /// </summary>
    public int LagMinutes { get; init; }
}

/// <summary>
/// A change order as the <c>project.change_order.approved</c> webhook gives it: what changed, never the amount.
/// </summary>
public sealed class ChangeOrderApiModel
{
    public string Id { get; init; }

    public string ProjectId { get; init; }

    public string Number { get; init; }

    public string Title { get; init; }

    public string PhaseId { get; init; }

    public string Category { get; init; }

    public int EffortDeltaMinutes { get; init; }

    public string Status { get; init; }

    public DateTime? DecidedUtc { get; init; }

    public string DecidedBy { get; init; }

    public DateTime? AppliedUtc { get; init; }

    /// <summary>
    /// Builds the model of a change order, without its amount.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <returns>The model.</returns>
    public static ChangeOrderApiModel From(ChangeOrder changeOrder)
    {
        ArgumentNullException.ThrowIfNull(changeOrder);

        return new ChangeOrderApiModel
        {
            Id = changeOrder.ItemId,
            ProjectId = changeOrder.ProjectId,
            Number = changeOrder.Number,
            Title = changeOrder.Title,
            PhaseId = changeOrder.PhaseId,
            Category = changeOrder.Category.ToString(),
            EffortDeltaMinutes = changeOrder.EffortDeltaMinutes,
            Status = changeOrder.Status.ToString(),
            DecidedUtc = changeOrder.DecidedUtc,
            DecidedBy = changeOrder.DecidedBy,
            AppliedUtc = changeOrder.AppliedUtc,
        };
    }
}

/// <summary>
/// The time on a project and its tasks, from Time Tracker: logged and approved minutes against the estimates. The cost of
/// the approved time is in it only for callers who may see the project's money.
/// </summary>
public sealed class ProjectTimeApiSummary
{
    public string ProjectId { get; init; }

    public string Number { get; init; }

    public int EstimateMinutes { get; init; }

    public int RemainingMinutes { get; init; }

    /// <summary>
    /// Gets the minutes of finished time logged on the project's tasks, and on the project itself.
    /// </summary>
    public int LoggedMinutes { get; init; }

    /// <summary>
    /// Gets the minutes of that time that are approved.
    /// </summary>
    public int ApprovedMinutes { get; init; }

    /// <summary>
    /// Gets how many timers are running on the project and its tasks.
    /// </summary>
    public int RunningEntries { get; init; }

    /// <summary>
    /// Gets the hours the budget plans.
    /// </summary>
    public decimal BudgetHours { get; init; }

    public IReadOnlyList<ProjectTaskTimeApiRow> Tasks { get; init; } = [];

    /// <summary>
    /// Gets the cost of the approved time, for callers who may see the project's money; otherwise
    /// <see langword="null"/>.
    /// </summary>
    public decimal? ApprovedLaborCost { get; init; }

    /// <summary>
    /// Gets the currency of <see cref="ApprovedLaborCost"/>.
    /// </summary>
    public string Currency { get; init; }
}

/// <summary>
/// The time on one task.
/// </summary>
public sealed class ProjectTaskTimeApiRow
{
    public string TaskId { get; init; }

    public string Number { get; init; }

    public string Title { get; init; }

    public string Status { get; init; }

    public int EstimateMinutes { get; init; }

    public int RemainingMinutes { get; init; }

    public int PercentComplete { get; init; }

    public int LoggedMinutes { get; init; }

    public int ApprovedMinutes { get; init; }
}

/// <summary>
/// A page of records from the projects API.
/// </summary>
/// <typeparam name="T">The record.</typeparam>
/// <param name="Items">The records.</param>
/// <param name="Total">How many match in all.</param>
/// <param name="Skip">How many were skipped.</param>
/// <param name="Take">How many were asked for.</param>
public sealed record ProjectApiPage<T>(IReadOnlyList<T> Items, int Total, int Skip, int Take);

/// <summary>
/// The page sizes of the projects API.
/// </summary>
public static class ProjectApiPaging
{
    /// <summary>
    /// The most records one page holds.
    /// </summary>
    public const int MaxTake = 200;

    /// <summary>
    /// The page size when none is asked for.
    /// </summary>
    public const int DefaultTake = 50;

    /// <summary>
    /// Gets how many to skip: never less than none.
    /// </summary>
    /// <param name="skip">What was asked for.</param>
    /// <returns>How many to skip.</returns>
    public static int ClampSkip(int? skip) => Math.Max(skip ?? 0, 0);

    /// <summary>
    /// Gets how many to take: the default when none is asked for, and never more than <see cref="MaxTake"/>.
    /// </summary>
    /// <param name="take">What was asked for.</param>
    /// <returns>How many to take.</returns>
    public static int ClampTake(int? take) => Math.Clamp(take ?? DefaultTake, 1, MaxTake);
}

/// <summary>
/// How the projects API writes and reads days.
/// </summary>
public static class ProjectApiDates
{
    /// <summary>
    /// The format of a day: yyyy-MM-dd.
    /// </summary>
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Writes a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns>The day as yyyy-MM-dd.</returns>
    public static string Format(DateOnly date)
        => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads a day.
    /// </summary>
    /// <param name="value">The day as yyyy-MM-dd.</param>
    /// <param name="date">The day.</param>
    /// <returns>Whether it was a day.</returns>
    public static bool TryParse(string value, out DateOnly date)
        => DateOnly.TryParseExact(value?.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
