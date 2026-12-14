using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// How firmly hours are booked.
/// </summary>
public enum AllocationKind
{
    /// <summary>Tentative: planned, not promised.</summary>
    Soft,

    /// <summary>Confirmed: promised; booking it over a person's capacity needs a reason and a permission.</summary>
    Hard,
}

/// <summary>
/// Hours of demand on a person over a range of their dates: an allocation, or scheduled work counted as one.
/// </summary>
public sealed class CapacityDemand
{
    /// <summary>
    /// Gets or sets what the demand is, such as the allocation's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the work the demand is for, or an empty reference.
    /// </summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>
    /// Gets or sets how firmly it is booked.
    /// </summary>
    public AllocationKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the first date.
    /// </summary>
    public DateOnly Start { get; set; }

    /// <summary>
    /// Gets or sets the last date.
    /// </summary>
    public DateOnly End { get; set; }

    /// <summary>
    /// Gets or sets the minutes of each working day in the range, or <see langword="null"/>.
    /// </summary>
    public int? MinutesPerDay { get; set; }

    /// <summary>
    /// Gets or sets the minutes spread over the working days of the range, or <see langword="null"/>.
    /// </summary>
    public int? TotalMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the demand was released; released demand counts for nothing.
    /// </summary>
    public bool Released { get; set; }

    /// <summary>
    /// Gets or sets whether a <see cref="TotalMinutes"/> demand whose range holds no working day is spread over every
    /// date of the range instead of being refused, as scheduled work is.
    /// </summary>
    public bool SpreadOverAnyDay { get; set; }
}

/// <summary>
/// One person's capacity and demand on one of their local dates (plan M12 E).
/// </summary>
public sealed class CapacityCell
{
    /// <summary>
    /// Gets or sets the date.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the minutes the person can work.
    /// </summary>
    public int CapacityMinutes { get; set; }

    /// <summary>
    /// Gets or sets the minutes booked or scheduled.
    /// </summary>
    public int DemandMinutes { get; set; }

    /// <summary>
    /// Gets or sets the minutes of confirmed (hard) demand.
    /// </summary>
    public int HardDemandMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the date has scheduled work (a contract day or a shift) and is not a holiday.
    /// </summary>
    public bool IsWorkingDay { get; set; }

    /// <summary>
    /// Gets whether the demand is more than the capacity.
    /// </summary>
    public bool IsOverallocated => DemandMinutes > CapacityMinutes;
}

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
