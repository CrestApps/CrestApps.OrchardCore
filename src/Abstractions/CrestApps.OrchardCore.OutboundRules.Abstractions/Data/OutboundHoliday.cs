namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// A legal holiday: a fixed day of the year, a computed one, or single dates.
/// </summary>
public sealed class OutboundHoliday
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the month of a fixed or computed day.
    /// </summary>
    public int? Month { get; set; }

    /// <summary>
    /// Gets or sets the day of the month of a fixed day.
    /// </summary>
    public int? Day { get; set; }

    /// <summary>
    /// Gets or sets the day of the week of a computed day, such as the Monday of 'the third Monday in January'.
    /// </summary>
    public DayOfWeek? Weekday { get; set; }

    /// <summary>
    /// Gets or sets which one in the month a computed day is; -1 is the last.
    /// </summary>
    public int? Occurrence { get; set; }

    /// <summary>
    /// Gets or sets how many days after the computed day it is, such as 1 for the day after Thanksgiving.
    /// </summary>
    public int OffsetDays { get; set; }

    /// <summary>
    /// Gets or sets how many days from Easter Sunday it is, such as -2 for Good Friday.
    /// </summary>
    public int? DaysFromEaster { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a fixed day on a Saturday is also kept on the Friday before, and one on
    /// a Sunday on the Monday after.
    /// </summary>
    public bool ObservedOnWeekday { get; set; }

    /// <summary>
    /// Gets or sets the dates of a day that is proclaimed each year.
    /// </summary>
    public DateOnly[] Dates { get; set; } = [];

    /// <summary>
    /// Gets or sets the first year it is a holiday.
    /// </summary>
    public int? FromYear { get; set; }

    /// <summary>
    /// Gets or sets the last year it is a holiday.
    /// </summary>
    public int? ToYear { get; set; }
}
