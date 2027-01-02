using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.Extensions.Logging;
using YesSql;
using YesSql.Services;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// Makes the time a clock keeps follow that clock: its entries are added, changed and removed, and cut around the time others
/// keep. Runs under the person's lock of its caller.
/// </summary>
public sealed class TimeEntrySynchronizer
{
    private readonly TimeEntryStore _entries;
    private readonly TimeEntryRules _rules;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeEntrySynchronizer"/> class.
    /// </summary>
    public TimeEntrySynchronizer(
        TimeEntryStore entries,
        TimeEntryRules rules,
        ISession session,
        IClock clock,
        ILogger<TimeEntrySynchronizer> logger)
    {
        _entries = entries;
        _rules = rules;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Syncs the time of a clock and saves it.
    /// </summary>
    /// <param name="sync">The clock's time.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entries of others the clock's time ended.</returns>
    public async Task<IReadOnlyList<TimeEntry>> SyncAsync(TimeEntrySync sync, CancellationToken cancellationToken = default)
    {
        var open = TimeTrackerIndexProvider.OpenEnd;
        var now = _clock.UtcNow;
        var desired = (await sync.BuildAsync(cancellationToken) ?? [])
            .Where(entry => !string.IsNullOrEmpty(entry.StageId) && entry.StartUtc <= now && (entry.EndUtc ?? open) > sync.FromUtc && entry.StartUtc < sync.ToUtc)
            .Select(entry => (Entry: entry, Start: TimeEntrySpans.Trim(sync.ReplacesRangeOnly && entry.StartUtc < sync.FromUtc ? sync.FromUtc : entry.StartUtc), End: entry.EndUtc is { } end ? TimeEntrySpans.Trim(end) : open))
            .Where(piece => piece.End > piece.Start)
            .OrderBy(piece => piece.Start)
            .ToList();
        var overrides = new HashSet<string>(sync.Overrides ?? [], StringComparer.Ordinal);

        // Read everything the new entries could touch, not only the range, so they are cut around all other time.
        var from = desired.Count > 0 && desired[0].Start < sync.FromUtc ? desired[0].Start : sync.FromUtc;
        var last = desired.Count > 0 ? desired.Max(piece => piece.End) : sync.ToUtc;
        var to = last > sync.ToUtc ? last : sync.ToUtc;
        var existing = await _session.Query<TimeEntry, TimeEntryIndex>(index => index.UserId == sync.UserId && index.StartUtc < to && index.EndUtc > from, collection: TimeTrackerConstants.CollectionName)
            .ListAsync(cancellationToken);

        // Time on an invoice stays as it was billed, whatever a clock says since: its clock's other time is kept around it.
        var billed = existing.Where(entry => !string.IsNullOrEmpty(entry.BilledInvoiceId)).ToList();
        var unused = existing.Where(entry => entry.ManagedBy == sync.ManagedBy && !billed.Contains(entry)).ToList();
        var overridden = existing.Where(entry => entry.ManagedBy is not null && overrides.Contains(entry.ManagedBy) && !billed.Contains(entry)).ToList();
        var ended = new List<TimeEntry>();
        var kept = new List<(DateTime Start, DateTime End)>();

        // A sync of a range keeps what it kept before the range: an entry running into it ends at its start, or goes
        // on, up to other time, when the range starts in the same stage.
        TimeEntry continued = null, continuation = null;

        if (sync.ReplacesRangeOnly)
        {
            foreach (var before in unused.Where(entry => entry.StartUtc < sync.FromUtc).ToList())
            {
                unused.Remove(before);

                if (continued is null
                    && desired.FirstOrDefault(piece => piece.Start == sync.FromUtc).Entry is { } next
                    && next.StageId == before.StageId
                    && next.SourceRef == before.SourceRef)
                {
                    (continued, continuation) = (before, next);
                }

                before.EndUtc = sync.FromUtc;
                await _entries.UpdateAsync(before, cancellationToken);
                kept.Add((before.StartUtc, sync.FromUtc));
            }
        }

        foreach (var left in existing.Where(entry => entry.ManagedBy != sync.ManagedBy && !overridden.Contains(entry) && !billed.Contains(entry) && entry.EndUtc is null))
        {
            if (desired.FirstOrDefault(piece => piece.Start > left.StartUtc) is { Entry: not null } next)
            {
                left.EndUtc = next.Start;
                await _entries.UpdateAsync(left, cancellationToken);
                ended.Add(left);
            }
        }

        var others = existing.Where(entry => billed.Contains(entry) || entry.ManagedBy != sync.ManagedBy && !overridden.Contains(entry)).Select(entry => (Start: entry.StartUtc, End: entry.EndUtc ?? open)).OrderBy(span => span.Start).ToList();

        foreach (var piece in desired)
        {
            await KeepAsync(sync, piece, ReferenceEquals(piece.Entry, continuation) ? continued : null, others, unused, kept, now, cancellationToken);
        }

        foreach (var old in unused)
        {
            await _entries.DeleteAsync(old, cancellationToken);
        }

        await CutOverriddenAsync(overridden, kept, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        if (_logger.IsEnabled(LogLevel.Warning))
        {
            LogBilledConflicts(sync, billed, desired, overrides);
        }

        return ended;
    }

    // Keeps one piece of the clock's time, cut around the time of others: an entry it has already, the one that goes on
    // from before the range, or a new one.
    private async Task KeepAsync(
        TimeEntrySync sync,
        (TimeEntry Entry, DateTime Start, DateTime End) desired,
        TimeEntry continued,
        List<(DateTime Start, DateTime End)> others,
        List<TimeEntry> unused,
        List<(DateTime Start, DateTime End)> kept,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var open = TimeTrackerIndexProvider.OpenEnd;
        var (entry, start, end) = desired;
        var originId = continued is null ? null : continued.OriginId ?? continued.ItemId;

        foreach (var (pieceStart, pieceEnd) in TimeEntrySpans.Subtract(start, end, others))
        {
            kept.Add((pieceStart, pieceEnd));

            DateTime? pieceEndUtc = pieceEnd == open ? null : pieceEnd;

            if (continued is not null && pieceStart == continued.EndUtc)
            {
                continued.EndUtc = pieceEndUtc;
                await _entries.UpdateAsync(continued, cancellationToken);

                continue;
            }

            var same = unused.FirstOrDefault(old => old.StageId == entry.StageId && old.StartUtc == pieceStart && old.EndUtc == pieceEndUtc && old.SourceRef == entry.SourceRef);

            if (same is not null)
            {
                unused.Remove(same);
                originId ??= same.OriginId ?? same.ItemId;

                continue;
            }

            var synced = new TimeEntry
            {
                ItemId = CrestApps.Core.UniqueId.GenerateId(),
                OriginId = originId,
                UserId = sync.UserId,
                UserName = sync.UserName ?? entry.UserName,
                StageId = entry.StageId,
                StartUtc = pieceStart,
                EndUtc = pieceEndUtc,
                Source = entry.Source ?? sync.Source ?? TimeTrackerConstants.Sources.Api,
                SourceRef = entry.SourceRef,
                ChargedTo = entry.ChargedTo,
                WorkRoleId = entry.WorkRoleId,
                Note = entry.Note,
                ManagedBy = sync.ManagedBy,
                CreatedBy = entry.CreatedBy ?? sync.ManagedBy,
                CreatedUtc = now,
            };

            await _rules.ApplyDefaultsAsync(synced, cancellationToken);
            originId ??= synced.ItemId;
            await _rules.ChargeAsync(synced, cancellationToken);
            await _entries.CreateAsync(synced, cancellationToken);
        }
    }

    // The time of a clock this one overrides is cut around this clock's, which that clock does too when it syncs.
    private async Task CutOverriddenAsync(List<TimeEntry> overridden, List<(DateTime Start, DateTime End)> kept, CancellationToken cancellationToken)
    {
        var open = TimeTrackerIndexProvider.OpenEnd;
        var ours = kept.OrderBy(span => span.Start).ToList();

        foreach (var other in overridden)
        {
            var pieces = TimeEntrySpans.Subtract(other.StartUtc, other.EndUtc ?? open, ours).ToList();

            if (pieces.Count == 1 && pieces[0].Start == other.StartUtc && pieces[0].End == (other.EndUtc ?? open))
            {
                continue;
            }

            if (pieces.Count == 0)
            {
                await _entries.DeleteAsync(other, cancellationToken);

                continue;
            }

            other.StartUtc = pieces[0].Start;
            other.EndUtc = pieces[0].End == open ? null : pieces[0].End;
            await _entries.UpdateAsync(other, cancellationToken);

            foreach (var (pieceStart, pieceEnd) in pieces.Skip(1))
            {
                await _entries.CreateAsync(TimeEntrySpans.Copy(other, pieceStart, pieceEnd == open ? null : pieceEnd), cancellationToken);
            }
        }
    }

    // Says which billed entries the clock no longer has, or has other time for.
    private void LogBilledConflicts(TimeEntrySync sync, List<TimeEntry> billed, List<(TimeEntry Entry, DateTime Start, DateTime End)> desired, HashSet<string> overrides)
    {
        foreach (var entry in billed)
        {
            var isKept = entry.ManagedBy == sync.ManagedBy
                ? desired.Exists(piece => piece.Entry.StageId == entry.StageId && piece.Start <= entry.StartUtc && piece.End >= entry.EndUtc)
                : entry.ManagedBy is null || !overrides.Contains(entry.ManagedBy) || !desired.Exists(piece => piece.Start < entry.EndUtc && piece.End > entry.StartUtc);

            if (!isKept)
            {
                _logger.LogWarning("The clock {Clock} no longer has the time entry {EntryId}, or has other time there. The entry is on the invoice {InvoiceId}, so it stays as it is.", sync.ManagedBy, entry.ItemId, entry.BilledInvoiceId);
            }
        }
    }
}
