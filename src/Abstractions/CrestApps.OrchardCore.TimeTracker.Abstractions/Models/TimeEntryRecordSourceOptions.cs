using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// The sources of the time logged on records, by the record's kind, such as <c>Ticket</c>. Code that logs time on a
/// record of any kind reads its source here, so the module that owns the record counts, charges and bills the time as
/// its own.
/// </summary>
public sealed class TimeEntryRecordSourceOptions
{
    /// <summary>
    /// Gets the source of time by the kind of the record it is logged on.
    /// </summary>
    public IDictionary<string, string> Sources { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the source of time logged on a record.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The source, or <see langword="null"/> when no module keeps time on records of its kind.</returns>
    public string SourceOf(RecordRef record)
        => !record.IsEmpty && Sources.TryGetValue(record.Kind, out var source) ? source : null;
}
