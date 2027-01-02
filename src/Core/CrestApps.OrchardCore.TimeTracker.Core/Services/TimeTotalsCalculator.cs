using CrestApps.OrchardCore.TimeTracker.Models;
using NodaTime;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// Adds up time entries per person, and per day when asked, by stage and by category.
/// </summary>
internal static class TimeTotalsCalculator
{
    /// <summary>
    /// Adds up entries.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="stages">The stages, by id.</param>
    /// <param name="factors">The factor of each category in use, by id.</param>
    /// <param name="query">The query that found the entries; its span cuts them.</param>
    /// <param name="zone">The time zone of the days.</param>
    /// <param name="byDay">Whether each day has a row of its own.</param>
    /// <param name="now">The end of time still running.</param>
    /// <returns>The rows, by person and day.</returns>
    public static IReadOnlyList<TimeTotalsRow> Calculate(
        IReadOnlyList<TimeEntry> entries,
        Dictionary<string, TimeStage> stages,
        Dictionary<string, decimal> factors,
        TimeEntryQuery query,
        DateTimeZone zone,
        bool byDay,
        DateTime now)
    {
        var rows = new Dictionary<(string UserId, DateOnly? Date), TimeTotalsRow>();

        foreach (var entry in entries)
        {
            var start = query.FromUtc is { } from && from > entry.StartUtc ? from : entry.StartUtc;
            var end = entry.EndUtc ?? now;

            if (query.ToUtc is { } to && to < end)
            {
                end = to;
            }

            foreach (var (pieceStart, pieceEnd, date) in Pieces(start, end, zone, byDay))
            {
                var minutes = (int)Math.Round((pieceEnd - pieceStart).TotalMinutes);

                if (minutes <= 0)
                {
                    continue;
                }

                var key = (entry.UserId, date);

                if (!rows.TryGetValue(key, out var row))
                {
                    row = new TimeTotalsRow { UserId = entry.UserId, UserName = entry.UserName, Date = date };
                    rows[key] = row;
                }

                row.TotalMinutes += minutes;
                row.MinutesByStage[entry.StageId ?? string.Empty] = row.MinutesByStage.GetValueOrDefault(entry.StageId ?? string.Empty) + minutes;

                if (entry.StageId is not null && stages.TryGetValue(entry.StageId, out var stage))
                {
                    foreach (var categoryId in stage.CategoryIds.Distinct(StringComparer.Ordinal))
                    {
                        if (factors.TryGetValue(categoryId, out var factor))
                        {
                            row.MinutesByCategory[categoryId] = row.MinutesByCategory.GetValueOrDefault(categoryId) + (minutes * factor);
                        }
                    }
                }
            }
        }

        return [.. rows.Values.OrderBy(row => row.UserName, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Date)];
    }

    // Splits a span at local midnights when totals are by day.
    private static IEnumerable<(DateTime Start, DateTime End, DateOnly? Date)> Pieces(DateTime start, DateTime end, DateTimeZone zone, bool byDay)
    {
        if (!byDay)
        {
            yield return (start, end, null);

            yield break;
        }

        var cursor = start;

        while (cursor < end)
        {
            var local = Instant.FromDateTimeUtc(DateTime.SpecifyKind(cursor, DateTimeKind.Utc)).InZone(zone);
            var date = local.Date;
            var nextMidnight = zone.AtStartOfDay(date.PlusDays(1)).ToDateTimeUtc();
            var pieceEnd = nextMidnight < end ? nextMidnight : end;

            yield return (cursor, pieceEnd, new DateOnly(date.Year, date.Month, date.Day));

            cursor = pieceEnd;
        }
    }
}
