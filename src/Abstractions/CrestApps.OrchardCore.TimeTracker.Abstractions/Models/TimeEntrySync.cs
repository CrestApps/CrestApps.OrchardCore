namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Entries another clock keeps for a person over a range, to replace the ones it kept there before.
/// </summary>
public sealed class TimeEntrySync
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's user name.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the clock's <see cref="ExternalTimeClockInfo.Id"/>.
    /// </summary>
    public string ManagedBy { get; set; }

    /// <summary>
    /// Gets or sets the source the entries are recorded with when they don't say.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the start of the range, in UTC; entries touching the range are replaced.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of the range, in UTC.
    /// </summary>
    public DateTime ToUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the sync replaces only the time inside its range, such as the last minutes of a log it
    /// reads as it grows: the clock's entry running into the range ends at its start, or goes on when the range starts
    /// in the same stage. Otherwise every entry of the clock touching the range is replaced.
    /// </summary>
    public bool ReplacesRangeOnly { get; set; }

    /// <summary>
    /// Gets or sets the clocks whose entries this one's are kept over: theirs are cut around this clock's entries
    /// instead of this clock's around theirs, such as contact center states over the time clock's work.
    /// </summary>
    public IReadOnlyCollection<string> Overrides { get; set; } = [];

    /// <summary>
    /// Gets or sets what builds the entries, read under the person's lock so two syncs never write stale time. Each
    /// needs its stage and start; an entry with no end is the one the person is in now.
    /// </summary>
    public Func<CancellationToken, Task<IReadOnlyList<TimeEntry>>> BuildAsync { get; set; }
}
