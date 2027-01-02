using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Api;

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
