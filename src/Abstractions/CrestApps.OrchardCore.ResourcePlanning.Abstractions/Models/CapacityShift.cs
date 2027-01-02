namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// A shift on a date: either in local wall times (<see cref="Date"/>, <see cref="Start"/>, <see cref="End"/>) or as
/// UTC instants (<see cref="StartUtc"/>, <see cref="EndUtc"/>). It belongs to the local date it starts on.
/// </summary>
public sealed class CapacityShift
{
    /// <summary>
    /// Gets or sets the local date it starts on, for a shift in wall times.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets the local start, for a shift in wall times.
    /// </summary>
    public TimeOnly? Start { get; set; }

    /// <summary>
    /// Gets or sets the local end, for a shift in wall times; one not after the start ends the next day.
    /// </summary>
    public TimeOnly? End { get; set; }

    /// <summary>
    /// Gets or sets the start, for a shift as instants.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the end, for a shift as instants.
    /// </summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>
    /// Gets or sets the unpaid breaks, in minutes.
    /// </summary>
    public int BreakMinutes { get; set; }

    /// <summary>
    /// Makes a shift in local wall times.
    /// </summary>
    /// <param name="date">The date it starts on.</param>
    /// <param name="start">The start.</param>
    /// <param name="end">The end.</param>
    /// <param name="breakMinutes">The unpaid breaks, in minutes.</param>
    /// <returns>The shift.</returns>
    public static CapacityShift Local(DateOnly date, TimeOnly start, TimeOnly end, int breakMinutes = 0)
        => new() { Date = date, Start = start, End = end, BreakMinutes = breakMinutes };

    /// <summary>
    /// Makes a shift between two instants.
    /// </summary>
    /// <param name="startUtc">The start.</param>
    /// <param name="endUtc">The end.</param>
    /// <param name="breakMinutes">The unpaid breaks, in minutes.</param>
    /// <returns>The shift.</returns>
    public static CapacityShift Utc(DateTime startUtc, DateTime endUtc, int breakMinutes = 0)
        => new() { StartUtc = startUtc, EndUtc = endUtc, BreakMinutes = breakMinutes };
}
