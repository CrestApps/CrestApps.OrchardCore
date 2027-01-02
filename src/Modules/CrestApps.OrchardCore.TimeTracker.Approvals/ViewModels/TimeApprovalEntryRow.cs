using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;

/// <summary>
/// An entry of a period, as people see it.
/// </summary>
public sealed class TimeApprovalEntryRow
{
    /// <summary>
    /// Gets or sets the entry.
    /// </summary>
    public TimeEntry Entry { get; set; }

    /// <summary>
    /// Gets or sets the stage's name.
    /// </summary>
    public string StageName { get; set; }

    /// <summary>
    /// Gets or sets the stage's color.
    /// </summary>
    public string StageColor { get; set; }

    /// <summary>
    /// Gets or sets whether the stage is billed.
    /// </summary>
    public bool Billable { get; set; }

    /// <summary>
    /// Gets or sets the start, in the period's time zone.
    /// </summary>
    public DateTime Start { get; set; }

    /// <summary>
    /// Gets or sets the end, in the period's time zone, or <see langword="null"/> while it runs.
    /// </summary>
    public DateTime? End { get; set; }

    /// <summary>
    /// Gets or sets the minutes.
    /// </summary>
    public int Minutes { get; set; }
}
