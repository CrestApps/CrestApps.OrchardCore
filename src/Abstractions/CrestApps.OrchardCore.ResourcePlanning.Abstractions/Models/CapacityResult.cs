namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// What the capacity calculator found for a person over a view of dates, or why it refused the input.
/// </summary>
public sealed class CapacityResult
{
    /// <summary>
    /// Gets or sets why the input was refused (one of <see cref="ResourcePlanningConstants.CapacityErrors"/>), or
    /// <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets each date of the view, in order.
    /// </summary>
    public IReadOnlyList<CapacityCell> Cells { get; set; } = [];

    /// <summary>
    /// Gets whether the input was refused.
    /// </summary>
    public bool Failed => Error is not null;

    /// <summary>
    /// Gets the capacity of the view, in minutes.
    /// </summary>
    public int CapacityMinutes => Cells.Sum(cell => cell.CapacityMinutes);

    /// <summary>
    /// Gets the demand of the view, in minutes.
    /// </summary>
    public int DemandMinutes => Cells.Sum(cell => cell.DemandMinutes);

    /// <summary>
    /// Gets the dates whose demand is more than their capacity.
    /// </summary>
    public IEnumerable<DateOnly> OverallocatedDates => Cells.Where(cell => cell.IsOverallocated).Select(cell => cell.Date);

    /// <summary>
    /// Gets the demand as a share of the capacity, in percent with 2 places rounded away from zero, or
    /// <see langword="null"/> when there is no capacity.
    /// </summary>
    public decimal? UtilizationPercent => Utilization(DemandMinutes, CapacityMinutes);

    /// <summary>
    /// Works out a utilization: demand over capacity, in percent with 2 places rounded away from zero.
    /// </summary>
    /// <param name="demandMinutes">The demand.</param>
    /// <param name="capacityMinutes">The capacity.</param>
    /// <returns>The percent, or <see langword="null"/> when there is no capacity.</returns>
    public static decimal? Utilization(long demandMinutes, long capacityMinutes)
        => capacityMinutes <= 0 ? null : Math.Round(100m * demandMinutes / capacityMinutes, 2, MidpointRounding.AwayFromZero);
}
