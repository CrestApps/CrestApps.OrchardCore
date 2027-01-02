using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// A person in a column: capacity, demand, and the work behind the demand.
/// </summary>
public sealed class BoardCell
{
    /// <summary>Gets or sets the column.</summary>
    public BoardColumn Column { get; set; }

    /// <summary>Gets or sets the minutes the person can work.</summary>
    public int CapacityMinutes { get; set; }

    /// <summary>Gets or sets the minutes booked or scheduled.</summary>
    public int DemandMinutes { get; set; }

    /// <summary>Gets or sets the confirmed minutes.</summary>
    public int HardMinutes { get; set; }

    /// <summary>Gets or sets whether a day of the column is over capacity.</summary>
    public bool Overallocated { get; set; }

    /// <summary>Gets or sets the work in the column.</summary>
    public IReadOnlyList<BoardItem> Items { get; set; } = [];

    /// <summary>Gets the utilization of the cell.</summary>
    public decimal? UtilizationPercent => CapacityResult.Utilization(DemandMinutes, CapacityMinutes);

    /// <summary>
    /// Gets how full the cell is: off (no capacity, no demand), free, light, busy, full or over.
    /// </summary>
    public string Level
        => Overallocated || (CapacityMinutes == 0 && DemandMinutes > 0)
            ? "over"
            : CapacityMinutes == 0
                ? "off"
                : UtilizationPercent switch
                {
                    0 => "free",
                    < 50 => "light",
                    < 85 => "busy",
                    _ => "full",
                };
}
