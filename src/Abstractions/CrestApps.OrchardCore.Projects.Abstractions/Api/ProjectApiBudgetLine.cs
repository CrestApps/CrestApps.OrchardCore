namespace CrestApps.OrchardCore.Projects.Api;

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
