namespace CrestApps.OrchardCore.ResourcePlanning.Models;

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
