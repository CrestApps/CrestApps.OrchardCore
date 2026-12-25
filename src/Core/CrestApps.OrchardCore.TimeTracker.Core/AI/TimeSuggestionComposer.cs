using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.TimeTracker.Core.AI;

/// <summary>
/// A block of a person's day the time suggestion proposes: one record, with the minutes of the work on it.
/// </summary>
public sealed class TimeSuggestionCandidate
{
    /// <summary>Gets or sets the record the time is for.</summary>
    public RecordRef Subject { get; set; }

    /// <summary>Gets or sets what the work was about.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the kinds of activity, such as TicketReply or CalendarEvent.</summary>
    public List<string> Kinds { get; set; } = [];

    /// <summary>Gets or sets when the first piece of work started, in UTC.</summary>
    public DateTime StartUtc { get; set; }

    /// <summary>Gets or sets when the last piece ended, in UTC.</summary>
    public DateTime EndUtc { get; set; }

    /// <summary>Gets or sets the minutes worked, overlaps counted once.</summary>
    public int Minutes { get; set; }
}

/// <summary>
/// Time already logged on a day.
/// </summary>
/// <param name="Subject">The record it was logged for, as <c>Kind:Id</c>, or <see langword="null"/>.</param>
/// <param name="StartUtc">When it started, in UTC.</param>
/// <param name="EndUtc">When it ended, in UTC, or <see langword="null"/> while it runs.</param>
public sealed record LoggedTime(string Subject, DateTime StartUtc, DateTime? EndUtc);

/// <summary>
/// A time stage a suggestion may choose.
/// </summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Code">Its code.</param>
public sealed record TimeSuggestionStage(string Id, string Name, string Code);

/// <summary>
/// Suggests a person's time for a day from their own activity: the work on each record on that local day, overlaps
/// counted once, minus what is already logged. The durations are computed here; the model only chooses each block's
/// stage and writes its note, and a block it names that was not proposed is dropped. Nothing is logged until the person
/// accepts.
/// </summary>
public static class TimeSuggestionComposer
{
    /// <summary>The prompt template.</summary>
    public const string Template = "time-entry-suggestions";

    /// <summary>The minutes a moment of work without an end, such as one reply, counts for.</summary>
    public const int MomentMinutes = 10;

    /// <summary>
    /// The start and end, in UTC, of a local day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="zone">The person's time zone.</param>
    /// <returns>The period.</returns>
    public static (DateTime FromUtc, DateTime ToUtc) Day(DateOnly day, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        return (
            CalendarTime.ToUtc(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone),
            CalendarTime.ToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone));
    }

    /// <summary>
    /// The blocks of a day: the activity that started on it, by record, minus what is logged.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="activity">Activity; only the person's own is read.</param>
    /// <param name="logged">What they already logged that day.</param>
    /// <param name="day">The day.</param>
    /// <param name="zone">Their time zone.</param>
    /// <returns>The blocks, earliest first.</returns>
    public static IReadOnlyList<TimeSuggestionCandidate> Candidates(string userId, IEnumerable<TimeActivity> activity, IEnumerable<LoggedTime> logged, DateOnly day, TimeZoneInfo zone)
    {
        var (fromUtc, toUtc) = Day(day, zone);
        var loggedList = (logged ?? []).ToList();
        var loggedSubjects = loggedList.Where(item => !string.IsNullOrEmpty(item.Subject)).Select(item => item.Subject).ToHashSet(StringComparer.Ordinal);
        var loggedIntervals = loggedList.Where(item => item.EndUtc is not null).Select(item => (item.StartUtc, End: item.EndUtc.Value)).ToList();
        var candidates = new List<TimeSuggestionCandidate>();

        foreach (var group in (activity ?? [])
            .Where(item => !string.IsNullOrEmpty(userId) && string.Equals(item.UserId, userId, StringComparison.Ordinal))
            .Where(item => !item.Subject.IsEmpty && item.StartUtc >= fromUtc && item.StartUtc < toUtc)
            .GroupBy(item => item.Subject))
        {
            // Time already logged for the record is not suggested again.
            if (loggedSubjects.Contains(group.Key.ToString()))
            {
                continue;
            }

            var intervals = Merge(group.Select(item => (item.StartUtc, End: Min(item.EndUtc is { } end && end > item.StartUtc ? end : item.StartUtc.AddMinutes(MomentMinutes), toUtc))));
            var minutes = intervals.Sum(interval => Minutes(Subtract(interval, loggedIntervals)));

            if (minutes <= 0)
            {
                continue;
            }

            candidates.Add(new TimeSuggestionCandidate
            {
                Subject = group.Key,
                Title = group.Select(item => item.Title).FirstOrDefault(title => !string.IsNullOrWhiteSpace(title)),
                Kinds = [.. group.Select(item => item.Kind).Distinct(StringComparer.Ordinal)],
                StartUtc = intervals[0].Start,
                EndUtc = intervals[^1].End,
                Minutes = (int)Math.Round(minutes, MidpointRounding.AwayFromZero),
            });
        }

        return [.. candidates.OrderBy(candidate => candidate.StartUtc)];
    }

    /// <summary>
    /// Writes the input of a time suggestion: the blocks and the stages to choose from.
    /// </summary>
    /// <param name="candidates">The blocks.</param>
    /// <param name="stages">The stages the person may log.</param>
    /// <returns>The input.</returns>
    public static string Input(IReadOnlyList<TimeSuggestionCandidate> candidates, IReadOnlyList<TimeSuggestionStage> stages)
        => AISuggestionGuards.ToInput(new
        {
            blocks = (candidates ?? []).Select(candidate => new
            {
                subject = candidate.Subject.ToString(),
                title = candidate.Title,
                kinds = candidate.Kinds,
                minutes = candidate.Minutes,
            }),
            stages = (stages ?? []).Select(stage => new { id = stage.Id, name = stage.Name, code = stage.Code }),
        });

    /// <summary>
    /// Reads a time suggestion: a stage and a note for each proposed block. A block the model names that was not proposed
    /// is dropped; a block it leaves out keeps the first stage; a stage outside the list is replaced by the first.
    /// </summary>
    /// <param name="answer">The model's answer.</param>
    /// <param name="candidates">The blocks proposed.</param>
    /// <param name="stages">The stages.</param>
    /// <param name="nothing">The text when there is nothing to suggest.</param>
    /// <returns>The reading.</returns>
    public static AISuggestionReading Read(string answer, IReadOnlyList<TimeSuggestionCandidate> candidates, IReadOnlyList<TimeSuggestionStage> stages, string nothing)
    {
        var chosen = new Dictionary<string, (string Stage, string Note)>(StringComparer.Ordinal);

        if (AISuggestionGuards.ReadJsonObject(answer)?["entries"] is JsonArray entries)
        {
            foreach (var entry in entries.OfType<JsonObject>())
            {
                if (AISuggestionGuards.String(entry, "subject") is { } subject)
                {
                    chosen[subject] = (AISuggestionGuards.String(entry, "stage"), AISuggestionGuards.String(entry, "note"));
                }
            }
        }

        var fallback = stages is { Count: > 0 } ? stages[0] : null;
        var result = new JsonArray();
        var lines = new List<string>();

        foreach (var candidate in candidates ?? [])
        {
            var key = candidate.Subject.ToString();
            chosen.TryGetValue(key, out var choice);
            var stage = stages?.FirstOrDefault(item => string.Equals(item.Id, choice.Stage, StringComparison.OrdinalIgnoreCase) || string.Equals(item.Code, choice.Stage, StringComparison.OrdinalIgnoreCase)) ?? fallback;
            var note = string.IsNullOrWhiteSpace(choice.Note) ? candidate.Title : choice.Note.Trim();

            result.Add(new JsonObject
            {
                ["subject"] = key,
                ["stage"] = stage?.Id,
                ["stageName"] = stage?.Name,
                ["minutes"] = candidate.Minutes,
                ["startUtc"] = candidate.StartUtc.ToString("O", CultureInfo.InvariantCulture),
                ["endUtc"] = candidate.StartUtc.AddMinutes(candidate.Minutes).ToString("O", CultureInfo.InvariantCulture),
                ["note"] = note,
            });

            lines.Add($"{candidate.Minutes} min · {stage?.Name} · {note}");
        }

        return new AISuggestionReading
        {
            Text = lines.Count == 0 ? nothing : string.Join(Environment.NewLine, lines),
            Result = new JsonObject { ["entries"] = result, ["createdEntries"] = 0 },
        };
    }

    private static List<(DateTime Start, DateTime End)> Merge(IEnumerable<(DateTime Start, DateTime End)> intervals)
    {
        var merged = new List<(DateTime Start, DateTime End)>();

        foreach (var interval in intervals.Where(interval => interval.End > interval.Start).OrderBy(interval => interval.Start))
        {
            if (merged.Count > 0 && interval.Start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Max(merged[^1].End, interval.End));
            }
            else
            {
                merged.Add(interval);
            }
        }

        return merged;
    }

    private static List<(DateTime Start, DateTime End)> Subtract((DateTime Start, DateTime End) interval, IEnumerable<(DateTime Start, DateTime End)> logged)
    {
        var parts = new List<(DateTime Start, DateTime End)> { interval };

        foreach (var cut in logged)
        {
            parts = [.. parts.SelectMany(part => cut.End <= part.Start || cut.Start >= part.End
                ? [part]
                : new[] { (part.Start, Min(cut.Start, part.End)), (Max(cut.End, part.Start), part.End) }.Where(piece => piece.Item2 > piece.Item1))];
        }

        return parts;
    }

    private static double Minutes(IEnumerable<(DateTime Start, DateTime End)> intervals)
        => intervals.Sum(interval => (interval.End - interval.Start).TotalMinutes);

    private static DateTime Min(DateTime a, DateTime b)
        => a < b ? a : b;

    private static DateTime Max(DateTime a, DateTime b)
        => a > b ? a : b;
}
