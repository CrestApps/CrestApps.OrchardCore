namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// When something may be sold in a place: for each day of the week the minutes of the day from and to, in the person's time.
/// </summary>
/// <param name="Days">The seven days, Sunday first. A day without hours is closed.</param>
/// <param name="ClosedDays">The public holidays on which nothing may be sold.</param>
public sealed record SellingHours(IReadOnlyList<(int From, int To)?> Days, string ClosedDays = null)
{
    /// <summary>
    /// The same hours on every day.
    /// </summary>
    /// <param name="from">The first hour.</param>
    /// <param name="to">The hour it ends.</param>
    /// <returns>The hours.</returns>
    public static SellingHours EveryDay(double from, double to)
        => Week((from, to), (from, to), (from, to));

    /// <summary>
    /// Hours for weekdays, Saturday and Sunday.
    /// </summary>
    /// <param name="weekdays">Monday to Friday.</param>
    /// <param name="saturday">Saturday.</param>
    /// <param name="sunday">Sunday.</param>
    /// <param name="closedDays">The public holidays on which nothing may be sold.</param>
    /// <returns>The hours.</returns>
    public static SellingHours Week((double From, double To)? weekdays, (double From, double To)? saturday, (double From, double To)? sunday, string closedDays = null)
    {
        var weekday = ToMinutes(weekdays);

        return new SellingHours([ToMinutes(sunday), weekday, weekday, weekday, weekday, weekday, ToMinutes(saturday)], closedDays);
    }

    /// <summary>
    /// Whether the hours allow a moment.
    /// </summary>
    /// <param name="local">The moment, in the person's time.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public bool Allow(DateTime local)
        => Days[(int)local.DayOfWeek] is { } day &&
            local.TimeOfDay >= TimeSpan.FromMinutes(day.From) &&
            local.TimeOfDay < TimeSpan.FromMinutes(day.To) &&
            (ClosedDays is null || !PublicHolidays.Contains(ClosedDays, DateOnly.FromDateTime(local)));

    private static (int From, int To)? ToMinutes((double From, double To)? hours)
        => hours is { } value ? ((int)(value.From * 60), (int)(value.To * 60)) : null;
}
