namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// A column of the board: a range of dates.
/// </summary>
/// <param name="Start">The first date.</param>
/// <param name="End">The last date.</param>
/// <param name="Label">What its header says.</param>
public sealed record BoardColumn(DateOnly Start, DateOnly End, string Label)
{
    /// <summary>
    /// Gets whether a date is in the column.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>Whether it is.</returns>
    public bool Contains(DateOnly date) => date >= Start && date <= End;
}
