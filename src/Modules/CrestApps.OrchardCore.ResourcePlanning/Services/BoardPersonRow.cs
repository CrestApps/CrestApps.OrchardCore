using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// A person's row: their capacity and demand in each column.
/// </summary>
public sealed class BoardPersonRow
{
    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the person's utilization target, in percent.</summary>
    public int TargetPercent { get; set; }

    /// <summary>Gets or sets why the person's capacity can't be worked out, or <see langword="null"/>.</summary>
    public string Error { get; set; }

    /// <summary>Gets or sets a cell per column.</summary>
    public IReadOnlyList<BoardCell> Cells { get; set; } = [];

    /// <summary>Gets the capacity of the row.</summary>
    public int CapacityMinutes => Cells.Sum(cell => cell.CapacityMinutes);

    /// <summary>Gets the demand of the row.</summary>
    public int DemandMinutes => Cells.Sum(cell => cell.DemandMinutes);

    /// <summary>Gets the utilization of the row.</summary>
    public decimal? UtilizationPercent => CapacityResult.Utilization(DemandMinutes, CapacityMinutes);
}
