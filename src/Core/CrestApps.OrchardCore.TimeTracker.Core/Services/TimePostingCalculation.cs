namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// What posting a period gives: the billed minutes and amount of each entry with uncovered minutes, and the rate of each
/// rated entry, in entry start order; or why the period can't be posted.
/// </summary>
public sealed class TimePostingCalculation
{
    /// <summary>
    /// Gets or sets why it can't be posted: <see cref="TimeEntryPostingCalculator.InvalidMinutes"/> or
    /// <see cref="TimeEntryPostingCalculator.InvalidRounding"/>; <see langword="null"/> when it can.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the billable items: one per entry with billed minutes.
    /// </summary>
    public List<(string EntryId, int Minutes, decimal Amount)> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets the rate snapshots: one per billable-stage entry that is not work order time.
    /// </summary>
    public List<(string EntryId, decimal BillRate)> Snapshots { get; set; } = [];
}
