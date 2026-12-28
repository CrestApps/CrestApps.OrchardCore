namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// What a project command did: the record as it is now, or why it was refused.
/// </summary>
/// <typeparam name="T">The record.</typeparam>
public sealed class ProjectResult<T>
    where T : class
{
    /// <summary>
    /// Gets the record, when the command succeeded.
    /// </summary>
    public T Value { get; init; }

    /// <summary>
    /// Gets why the command was refused; empty when it succeeded.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets the value the command was refused for, such as <c>Status</c> for a move the project can't make, or
    /// <see langword="null"/>.
    /// </summary>
    public string Field { get; init; }

    /// <summary>
    /// Gets the warnings of a command that succeeded, such as a pin that conflicts.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>
    /// Gets whether the command succeeded.
    /// </summary>
    public bool Succeeded => Errors.Count == 0 && Value is not null;

    /// <summary>
    /// A command that succeeded.
    /// </summary>
    /// <param name="value">The record.</param>
    /// <param name="warnings">The warnings.</param>
    /// <returns>The result.</returns>
    public static ProjectResult<T> Success(T value, IReadOnlyList<string> warnings = null)
        => new() { Value = value, Warnings = warnings ?? [] };

    /// <summary>
    /// A command that was refused.
    /// </summary>
    /// <param name="errors">Why.</param>
    /// <returns>The result.</returns>
    public static ProjectResult<T> Failure(params string[] errors)
        => new() { Errors = errors };
}

/// <summary>
/// Something that keeps a project from closing.
/// </summary>
/// <param name="Code">The blocker, one of <see cref="ProjectsConstants.CloseBlockers"/> or another module's code.</param>
/// <param name="Message">What it is, for people.</param>
/// <param name="Count">How many records block.</param>
public sealed record ProjectCloseBlocker(string Code, string Message, int Count);

/// <summary>
/// What the schedule of a project became after a recalculation.
/// </summary>
public sealed class ProjectScheduleOutcome
{
    /// <summary>
    /// Gets or sets why the schedule could not be worked out, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the task the error is about.
    /// </summary>
    public string ErrorTaskId { get; set; }

    /// <summary>
    /// Gets or sets how many tasks changed and were saved.
    /// </summary>
    public int ChangedTasks { get; set; }

    /// <summary>
    /// Gets or sets the tasks pinned earlier than their predecessors allow.
    /// </summary>
    public IReadOnlyList<string> PinConflicts { get; set; } = [];

    /// <summary>
    /// Gets whether the schedule was worked out.
    /// </summary>
    public bool Succeeded => Error is null;
}

/// <summary>
/// A cost of a project from a cost source: approved time at cost, an approved expense, parts used.
/// </summary>
public sealed class ProjectCost
{
    /// <summary>
    /// Gets or sets the kind of record the cost comes from, such as <c>TimeEntry</c>.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the record the cost comes from.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the task the cost is on, or <see langword="null"/>.
    /// </summary>
    public string TaskId { get; set; }

    /// <summary>
    /// Gets or sets what the cost is for.
    /// </summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>
    /// Gets or sets the day of the cost.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the minutes of time, for labor.
    /// </summary>
    public int Minutes { get; set; }

    /// <summary>
    /// Gets or sets the amount at cost.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency of the amount.
    /// </summary>
    public string Currency { get; set; }
}

/// <summary>
/// A project's budget against its actuals.
/// </summary>
public sealed class ProjectBudgetSummary
{
    /// <summary>
    /// Gets or sets the hours budgeted.
    /// </summary>
    public decimal PlannedHours { get; set; }

    /// <summary>
    /// Gets or sets the amount budgeted, at cost.
    /// </summary>
    public decimal PlannedAmount { get; set; }

    /// <summary>
    /// Gets or sets the minutes of approved time.
    /// </summary>
    public int ActualMinutes { get; set; }

    /// <summary>
    /// Gets or sets the actual cost, in the project's currency.
    /// </summary>
    public decimal ActualAmount { get; set; }

    /// <summary>
    /// Gets or sets the actual cost of each category.
    /// </summary>
    public Dictionary<ProjectCostCategory, decimal> ActualByCategory { get; set; } = [];

    /// <summary>
    /// Gets or sets the planned amount of each category.
    /// </summary>
    public Dictionary<ProjectCostCategory, decimal> PlannedByCategory { get; set; } = [];

    /// <summary>
    /// Gets or sets the costs in another currency than the project's, left out of the totals.
    /// </summary>
    public int ForeignCurrencyCosts { get; set; }

    /// <summary>
    /// Gets or sets the cost forecast at completion: the actuals plus the remaining effort's share of the labor budget.
    /// </summary>
    public decimal ForecastAmount { get; set; }

    /// <summary>
    /// Gets the share of the budget used, in percent, or <see langword="null"/> without a budget.
    /// </summary>
    public decimal? PercentUsed => PlannedAmount > 0 ? Math.Round(100m * ActualAmount / PlannedAmount, 1, MidpointRounding.AwayFromZero) : null;

    /// <summary>
    /// Gets or sets the costs read.
    /// </summary>
    public IReadOnlyList<ProjectCost> Costs { get; set; } = [];
}

/// <summary>
/// The projects a user may see.
/// </summary>
public sealed class ProjectScope
{
    /// <summary>
    /// Gets or sets whether the user sees every project.
    /// </summary>
    public bool All { get; set; }

    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the projects the user manages or is on the team of, when <see cref="All"/> is <see langword="false"/>.
    /// </summary>
    public IReadOnlyCollection<string> ProjectIds { get; set; } = [];

    /// <summary>
    /// Gets whether the scope lets the user see a project.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <returns>Whether it does.</returns>
    public bool Allows(string projectId)
        => !string.IsNullOrEmpty(projectId) && (All || ProjectIds.Contains(projectId, StringComparer.Ordinal));
}

/// <summary>
/// A page of projects.
/// </summary>
public sealed class ProjectListQuery
{
    /// <summary>
    /// Gets or sets a text the number or name contains.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status, or <see langword="null"/> for any.
    /// </summary>
    public ProjectStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the account, or <see langword="null"/> for any.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the manager, or <see langword="null"/> for any.
    /// </summary>
    public string ManagerUserId { get; set; }

    /// <summary>
    /// Gets or sets how many to skip.
    /// </summary>
    public int Skip { get; set; }

    /// <summary>
    /// Gets or sets how many to take, at most 200.
    /// </summary>
    public int Take { get; set; } = 50;
}
