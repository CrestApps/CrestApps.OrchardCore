using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Names the records time was logged on (a project task, a ticket...) for the Time Entries list, through the modules
/// that keep them, so a row shows the task's number and name rather than the kind of record. A record the viewer may not
/// open, such as a task of a project they aren't on, is named only by its kind.
/// </summary>
internal static class TimeEntrySourceRecords
{
    /// <summary>
    /// Names the records the entries were logged on.
    /// </summary>
    /// <param name="directory">The record directory; <see langword="null"/> when no module registers records.</param>
    /// <param name="localizer">The localizer of the kinds' names.</param>
    /// <param name="user">The viewer.</param>
    /// <param name="entries">The entries.</param>
    /// <param name="cancellationToken">A token to cancel the lookups.</param>
    /// <returns>The records the viewer may open, and the name of each kind, such as "Project Task".</returns>
    public static async Task<(Dictionary<RecordRef, RecordSummary> Records, Dictionary<string, string> KindNames)> ResolveAsync(
        IRecordDirectory directory,
        IStringLocalizerFactory localizer,
        ClaimsPrincipal user,
        IEnumerable<TimeEntry> entries,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(entries);

        var records = new Dictionary<RecordRef, RecordSummary>();
        var kindNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var refs = entries
            .Select(entry => RecordRef.TryParse(entry.SourceRef, out var record) ? record : default)
            .Where(record => !record.IsEmpty)
            .Distinct()
            .ToList();

        if (refs.Count == 0 || directory is null)
        {
            return (records, kindNames);
        }

        foreach (var kind in refs.Select(record => record.Kind).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (directory.GetSource(kind) is { } source)
            {
                kindNames[kind] = localizer.Localize(source.DisplayName).Value;
            }
        }

        foreach (var (record, summary) in await directory.GetSummariesAsync(refs, cancellationToken))
        {
            if (directory.GetSource(record.Kind) is { } source && await source.CanViewAsync(user, record.Id, cancellationToken))
            {
                records[record] = summary;
            }
        }

        return (records, kindNames);
    }
}
