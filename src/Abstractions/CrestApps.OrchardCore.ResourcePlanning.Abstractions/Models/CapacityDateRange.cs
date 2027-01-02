namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// A range of dates, both included.
/// </summary>
/// <param name="Start">The first date.</param>
/// <param name="End">The last date.</param>
public readonly record struct CapacityDateRange(DateOnly Start, DateOnly End)
{
    /// <summary>
    /// Gets whether a date is in the range.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>Whether it is.</returns>
    public bool Contains(DateOnly date) => date >= Start && date <= End;
}
