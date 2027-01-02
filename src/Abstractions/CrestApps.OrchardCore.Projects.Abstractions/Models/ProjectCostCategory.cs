namespace CrestApps.OrchardCore.Projects.Models;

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
