using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says how time on the records of one kind, such as tickets or project tasks, is saved. The module that keeps the
/// records registers one with <c>AddTimeEntryRecordOwner</c>, so time that something else logs on a record (an accepted
/// suggestion) has the source and source ref the owner's own time has: it counts in the record's totals and is charged
/// and billed the same way.
/// </summary>
public interface ITimeEntryRecordOwner
{
    /// <summary>
    /// Gets the kind of record, as in <see cref="RecordRef.Kind"/>.
    /// </summary>
    string RecordKind { get; }

    /// <summary>
    /// Fills a new entry as the owner saves time logged on a record: its <see cref="TimeEntry.Source"/> and
    /// <see cref="TimeEntry.SourceRef"/>, and what else the record gives its time, such as a work role. Leave
    /// <see cref="TimeEntry.ChargedTo"/> to the charge resolvers, which are asked when the entry is created.
    /// </summary>
    /// <param name="entry">The entry, not saved yet.</param>
    /// <param name="recordId">The record the time is for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task FillAsync(TimeEntry entry, string recordId, CancellationToken cancellationToken = default);
}
