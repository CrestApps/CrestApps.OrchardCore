using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A project: fixed-scope work for an account (or the company itself), planned in phases and tasks on a working
/// calendar, with a budget, baselines and change orders. Phases, budget lines and baselines are few and edited with the
/// project, so they live inside its document (decision D-08); tasks are many and edited at the same time by different
/// people, so each is its own record (<see cref="ProjectTask"/>).
/// </summary>
public sealed class Project : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the number, such as PRJ-00042, given when the project is created.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the project delivers.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the project type (<see cref="ProjectType"/>), or <see langword="null"/>.
    /// </summary>
    public string TypeId { get; set; }

    /// <summary>
    /// Gets or sets the account the project is for, or <see langword="null"/> for an internal project.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets where the project stands.
    /// </summary>
    public ProjectStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the project manager's view of how it is going.
    /// </summary>
    public ProjectHealth Health { get; set; }

    /// <summary>
    /// Gets or sets why the health is what it is.
    /// </summary>
    public string HealthComment { get; set; }

    /// <summary>
    /// Gets or sets the day the work starts, in the project calendar's time zone. The schedule starts at its first
    /// working minute.
    /// </summary>
    public DateOnly StartDate { get; set; }

    /// <summary>
    /// Gets or sets the day the work should be done by, or <see langword="null"/>.
    /// </summary>
    public DateOnly? TargetEndDate { get; set; }

    /// <summary>
    /// Gets or sets the Business Hours schedule the project works by: its weekly hours, holidays and time zone. Without
    /// one, the project works Monday to Friday, 09:00 to 17:00 in the site's time zone.
    /// </summary>
    public string HoursScheduleId { get; set; }

    /// <summary>
    /// Gets or sets the user who manages the project.
    /// </summary>
    public string ManagerUserId { get; set; }

    /// <summary>
    /// Gets or sets the people on the project and the work roles they fill.
    /// </summary>
    public List<ProjectMember> Team { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreement the project's work is charged to, or <see langword="null"/>.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the estimate the project was made from, or <see langword="null"/>.
    /// </summary>
    public string EstimateId { get; set; }

    /// <summary>
    /// Gets or sets the section of the estimate the project was made from, when it was made from one.
    /// </summary>
    public string EstimateSectionId { get; set; }

    /// <summary>
    /// Gets or sets the template the project was made from, or <see langword="null"/>.
    /// </summary>
    public string TemplateId { get; set; }

    /// <summary>
    /// Gets or sets the currency of the budget, as an ISO 4217 code.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how the project is billed.
    /// </summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets the phases, at most <see cref="ProjectsConstants.MaxPhases"/>.
    /// </summary>
    public List<ProjectPhase> Phases { get; set; } = [];

    /// <summary>
    /// Gets or sets the budget, by phase and category.
    /// </summary>
    public List<ProjectBudgetLine> BudgetLines { get; set; } = [];

    /// <summary>
    /// Gets or sets the share of the budget, in percent, at which the project's observers are told; 0 turns it off.
    /// </summary>
    public int BudgetThresholdPercent { get; set; } = ProjectsConstants.DefaultBudgetThresholdPercent;

    /// <summary>
    /// Gets or sets the thresholds already reached, in percent, so each is told once.
    /// </summary>
    public List<int> ThresholdsReached { get; set; } = [];

    /// <summary>
    /// Gets or sets the baselines captured, at most <see cref="ProjectsConstants.MaxBaselines"/>, oldest first.
    /// </summary>
    public List<ProjectBaseline> Baselines { get; set; } = [];

    /// <summary>
    /// Gets or sets the first working minute of the schedule, in UTC, from the last recalculation.
    /// </summary>
    public DateTime? ScheduledStartUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of the schedule, in UTC, from the last recalculation.
    /// </summary>
    public DateTime? ScheduledFinishUtc { get; set; }

    /// <summary>
    /// Gets or sets when the schedule was last worked out, in UTC.
    /// </summary>
    public DateTime? ScheduledUtc { get; set; }

    /// <summary>
    /// Gets or sets why the project was closed although something kept it from closing.
    /// </summary>
    public string CloseOverrideReason { get; set; }

    /// <summary>
    /// Gets or sets the blockers the close override passed over.
    /// </summary>
    public List<string> OverriddenBlockers { get; set; } = [];

    /// <summary>
    /// Gets or sets when the project was closed, in UTC.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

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
/// A person on a project.
/// </summary>
public sealed class ProjectMember
{
    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the work role the person fills on the project, or <see langword="null"/>.
    /// </summary>
    public string WorkRoleId { get; set; }
}

/// <summary>
/// A phase of a project: a summary of the tasks under it, directly or through nested phases. Its dates and effort roll
/// up from those tasks after each recalculation.
/// </summary>
public sealed class ProjectPhase
{
    /// <summary>
    /// Gets or sets the id, unique within the project.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the order among the phases of the same parent.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets the phase this one sits in, or <see langword="null"/> at the top.
    /// </summary>
    public string ParentPhaseId { get; set; }

    /// <summary>
    /// Gets or sets whether the phase is completed. A phase completes only when all its tasks are completed or
    /// cancelled (plan M11 D rule 4).
    /// </summary>
    public bool Completed { get; set; }

    /// <summary>
    /// Gets or sets the earliest start of its tasks, in UTC, or <see langword="null"/> when it has none.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the latest finish of its tasks, in UTC, or <see langword="null"/> when it has none.
    /// </summary>
    public DateTime? FinishUtc { get; set; }

    /// <summary>
    /// Gets or sets the working minutes of its tasks.
    /// </summary>
    public int EffortMinutes { get; set; }
}

/// <summary>
/// A line of a project's budget.
/// </summary>
public sealed class ProjectBudgetLine
{
    /// <summary>
    /// Gets or sets the id, unique within the project.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the phase the line is for, or <see langword="null"/> for the whole project.
    /// </summary>
    public string PhaseId { get; set; }

    /// <summary>
    /// Gets or sets what the money is for.
    /// </summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>
    /// Gets or sets what the line covers, for people.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the hours budgeted, for labor.
    /// </summary>
    public decimal Hours { get; set; }

    /// <summary>
    /// Gets or sets the amount budgeted, in the project's currency, at cost.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the change order that added the line, or <see langword="null"/>.
    /// </summary>
    public string ChangeOrderId { get; set; }
}

/// <summary>
/// A snapshot of a project's schedule, effort and budget, to compare the plan against later.
/// </summary>
public sealed class ProjectBaseline
{
    /// <summary>
    /// Gets or sets the id, unique within the project.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name, such as "Baseline 1".
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets when it was captured, in UTC.
    /// </summary>
    public DateTime CapturedUtc { get; set; }

    /// <summary>
    /// Gets or sets who captured it.
    /// </summary>
    public string CapturedBy { get; set; }

    /// <summary>
    /// Gets or sets the budget's hours when it was captured.
    /// </summary>
    public decimal BudgetHours { get; set; }

    /// <summary>
    /// Gets or sets the budget's amount when it was captured.
    /// </summary>
    public decimal BudgetAmount { get; set; }

    /// <summary>
    /// Gets or sets the end of the schedule when it was captured, in UTC.
    /// </summary>
    public DateTime? FinishUtc { get; set; }

    /// <summary>
    /// Gets or sets each task's dates and effort when it was captured.
    /// </summary>
    public List<ProjectBaselineTask> Tasks { get; set; } = [];
}

/// <summary>
/// A task as a baseline captured it.
/// </summary>
public sealed class ProjectBaselineTask
{
    /// <summary>
    /// Gets or sets the task.
    /// </summary>
    public string TaskId { get; set; }

    /// <summary>
    /// Gets or sets its start, in UTC.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets its finish, in UTC.
    /// </summary>
    public DateTime? FinishUtc { get; set; }

    /// <summary>
    /// Gets or sets its estimated effort, in minutes.
    /// </summary>
    public int EstimateMinutes { get; set; }
}

/// <summary>
/// Where a project stands. Planning → Active ⇄ OnHold → Completed → Closed; Cancelled from Planning, Active or OnHold.
/// </summary>
public enum ProjectStatus
{
    /// <summary>Being planned: no time is logged yet.</summary>
    Planning,

    /// <summary>Work is under way.</summary>
    Active,

    /// <summary>Paused.</summary>
    OnHold,

    /// <summary>The work is done; it waits to be closed.</summary>
    Completed,

    /// <summary>Closed: no more time, tasks or changes.</summary>
    Closed,

    /// <summary>Stopped before it was done.</summary>
    Cancelled,
}

/// <summary>
/// The health of a project, as its manager rates it.
/// </summary>
public enum ProjectHealth
{
    /// <summary>On track.</summary>
    Green,

    /// <summary>At risk.</summary>
    Amber,

    /// <summary>In trouble.</summary>
    Red,
}

/// <summary>
/// How a project is billed.
/// </summary>
public enum ProjectBillingMethod
{
    /// <summary>The approved time and materials are billed.</summary>
    TimeAndMaterials,

    /// <summary>A fixed price, billed by milestones through the project's agreement.</summary>
    FixedPrice,

    /// <summary>Drawn from a retainer agreement.</summary>
    Retainer,

    /// <summary>Not billed.</summary>
    NonBillable,
}

/// <summary>
/// What a budget line or a cost is for.
/// </summary>
public enum ProjectCostCategory
{
    /// <summary>People's time.</summary>
    Labor,

    /// <summary>Expenses, such as travel.</summary>
    Expense,

    /// <summary>Materials and parts.</summary>
    Material,

    /// <summary>Anything else.</summary>
    Other,
}
