using System.Globalization;

namespace CrestApps.OrchardCore.FollowUps;

/// <summary>
/// Reads and writes a follow-up schedule as people type it: offsets after the anchor separated by commas, each a number
/// of days (<c>2</c> or <c>2d</c>), hours (<c>4h</c>) or minutes (<c>30m</c>), such as <c>2, 5, 10</c>.
/// </summary>
public static class FollowUpOffsets
{
    /// <summary>
    /// The most steps a schedule can have.
    /// </summary>
    public const int MaxSteps = 20;

    /// <summary>
    /// The longest offset, a year.
    /// </summary>
    public static readonly TimeSpan MaxOffset = TimeSpan.FromDays(366);

    /// <summary>
    /// Reads a schedule.
    /// </summary>
    /// <param name="text">The text, such as <c>2, 5, 10</c> or <c>4h, 2d</c>.</param>
    /// <param name="offsets">The offsets, in order and without repeats.</param>
    /// <returns><see langword="true"/> when every part is an offset from zero to a year and there are at most
    /// <see cref="MaxSteps"/>; an empty text is an empty schedule.</returns>
    public static bool TryParse(string text, out IReadOnlyList<TimeSpan> offsets)
    {
        offsets = [];

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var parsed = new SortedSet<TimeSpan>();

        foreach (var part in text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParseOne(part, out var offset))
            {
                return false;
            }

            parsed.Add(offset);
        }

        if (parsed.Count > MaxSteps)
        {
            return false;
        }

        offsets = [.. parsed];

        return true;
    }

    /// <summary>
    /// Writes a schedule the way <see cref="TryParse"/> reads it: whole days as numbers, other offsets in hours or
    /// minutes.
    /// </summary>
    /// <param name="offsets">The offsets.</param>
    /// <returns>The text, such as <c>2, 5, 10</c>.</returns>
    public static string Format(IEnumerable<TimeSpan> offsets)
        => offsets is null ? string.Empty : string.Join(", ", offsets.Order().Select(FormatOne));

    /// <summary>
    /// Writes one offset.
    /// </summary>
    /// <param name="offset">The offset.</param>
    /// <returns>The text, such as <c>2</c> for two days or <c>4h</c>.</returns>
    public static string FormatOne(TimeSpan offset)
    {
        if (offset.Ticks % TimeSpan.TicksPerDay == 0)
        {
            return ((long)offset.TotalDays).ToString(CultureInfo.InvariantCulture);
        }

        if (offset.Ticks % TimeSpan.TicksPerHour == 0)
        {
            return ((long)offset.TotalHours).ToString(CultureInfo.InvariantCulture) + "h";
        }

        return ((long)Math.Round(offset.TotalMinutes)).ToString(CultureInfo.InvariantCulture) + "m";
    }

    private static bool TryParseOne(string part, out TimeSpan offset)
    {
        offset = default;

        var text = part.Trim().TrimStart('+');
        var unit = 'd';

        if (text.Length > 0 && char.IsLetter(text[^1]))
        {
            unit = char.ToLowerInvariant(text[^1]);
            text = text[..^1].TrimEnd();
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
        {
            return false;
        }

        var ticks = unit switch
        {
            'd' => TimeSpan.TicksPerDay,
            'h' => TimeSpan.TicksPerHour,
            'm' => TimeSpan.TicksPerMinute,
            _ => 0,
        };

        // Checked before it is converted: a large number doesn't fit a TimeSpan.
        if (ticks == 0 || amount > MaxOffset.Ticks / ticks)
        {
            return false;
        }

        offset = TimeSpan.FromTicks(amount * ticks);

        return true;
    }
}
