using CrestApps.OrchardCore.TimeTracker.Models;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// Cuts spans of time around each other.
/// </summary>
internal static class TimeEntrySpans
{
    /// <summary>
    /// Gives the parts of a span that other time doesn't cover.
    /// </summary>
    /// <param name="start">The start of the span.</param>
    /// <param name="end">The end of the span.</param>
    /// <param name="others">The other time, sorted by start.</param>
    /// <returns>The parts, in order.</returns>
    public static IEnumerable<(DateTime Start, DateTime End)> Subtract(DateTime start, DateTime end, List<(DateTime Start, DateTime End)> others)
    {
        var cursor = start;

        foreach (var other in others)
        {
            if (other.End <= cursor || other.Start >= end)
            {
                continue;
            }

            if (other.Start > cursor)
            {
                yield return (cursor, other.Start);
            }

            cursor = other.End;

            if (cursor >= end)
            {
                yield break;
            }
        }

        if (cursor < end)
        {
            yield return (cursor, end);
        }
    }

    /// <summary>
    /// Cuts a time to the whole second it is stored with.
    /// </summary>
    /// <param name="value">The time, in UTC.</param>
    /// <returns>The time without its fraction of a second.</returns>
    public static DateTime Trim(DateTime value)
        => new(value.Ticks - (value.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);

    /// <summary>
    /// Copies an entry for another piece of its time.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="startUtc">The start of the piece.</param>
    /// <param name="endUtc">The end of the piece, or <see langword="null"/> while it runs.</param>
    /// <returns>A new entry, not stored yet, that names the entry it came from.</returns>
    public static TimeEntry Copy(TimeEntry entry, DateTime startUtc, DateTime? endUtc)
        => new()
        {
            ItemId = CrestApps.Core.UniqueId.GenerateId(),
            OriginId = entry.OriginId ?? entry.ItemId,
            UserId = entry.UserId,
            UserName = entry.UserName,
            StageId = entry.StageId,
            StartUtc = startUtc,
            EndUtc = endUtc,
            Source = entry.Source,
            SourceRef = entry.SourceRef,
            ChargedTo = entry.ChargedTo,
            WorkRoleId = entry.WorkRoleId,
            Note = entry.Note,
            ManagedBy = entry.ManagedBy,
            CreatedBy = entry.CreatedBy,
            CreatedUtc = entry.CreatedUtc,
            ReleasedUtc = entry.ReleasedUtc,
        };
}
