namespace CrestApps.OrchardCore.Projects.Models;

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
