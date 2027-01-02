namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The hours the service desk is open, in the company's time zone.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Weekdays">The days it is open.</param>
/// <param name="Open">When it opens.</param>
/// <param name="Close">When it closes.</param>
/// <param name="ClosedOn">The holidays.</param>
public sealed record ServiceHours(string Name, IReadOnlyList<DayOfWeek> Weekdays, TimeOnly Open, TimeOnly Close, IReadOnlyList<DateOnly> ClosedOn)
{
    /// <summary>
    /// Whether the desk opens on a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool IsOpenOn(DateOnly day)
        => Weekdays.Contains(day.DayOfWeek) && !ClosedOn.Contains(day);

    /// <summary>
    /// Counts the open time between two moments.
    /// </summary>
    /// <param name="from">The start.</param>
    /// <param name="to">The end.</param>
    /// <returns>The open time.</returns>
    public TimeSpan Between(DateTime from, DateTime to)
    {
        var total = TimeSpan.Zero;

        for (var day = DateOnly.FromDateTime(from); day <= DateOnly.FromDateTime(to); day = day.AddDays(1))
        {
            var (start, end) = Window(day, from);

            if (IsOpenOn(day) && Min(end, to) > start)
            {
                total += Min(end, to) - start;
            }
        }

        return total;

        static DateTime Min(DateTime first, DateTime second)
            => first < second ? first : second;
    }

    /// <summary>
    /// Gets the moment an amount of open time after another has passed.
    /// </summary>
    /// <param name="from">The moment it counts from.</param>
    /// <param name="time">The open time.</param>
    /// <returns>The moment.</returns>
    public DateTime Add(DateTime from, TimeSpan time)
    {
        if (time <= TimeSpan.Zero)
        {
            return from;
        }

        for (var day = DateOnly.FromDateTime(from); ; day = day.AddDays(1))
        {
            var (start, end) = Window(day, from);

            if (!IsOpenOn(day) || end <= start)
            {
                continue;
            }

            if (end - start >= time)
            {
                return start + time;
            }

            time -= end - start;
        }
    }

    private (DateTime Start, DateTime End) Window(DateOnly day, DateTime from)
    {
        var open = day.ToDateTime(Open);

        return (open > from ? open : from, day.ToDateTime(Close));
    }
}
