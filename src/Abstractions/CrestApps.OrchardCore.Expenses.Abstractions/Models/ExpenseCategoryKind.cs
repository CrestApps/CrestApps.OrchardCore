namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// How the expenses of a category are entered.
/// </summary>
public enum ExpenseCategoryKind
{
    /// <summary>An amount, from a receipt.</summary>
    Standard,

    /// <summary>A distance, priced by the mileage rate of the day.</summary>
    Mileage,

    /// <summary>A number of days, priced by the category's daily allowance.</summary>
    PerDiem,
}
