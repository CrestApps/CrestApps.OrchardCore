namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// The day a holiday that falls on a weekend is observed on.
/// </summary>
public enum TaxHolidayObservance
{
    /// <summary>
    /// The day itself.
    /// </summary>
    SameDay,

    /// <summary>
    /// The nearest weekday: the Friday before a Saturday, and the Monday after a Sunday.
    /// </summary>
    NearestWeekday,

    /// <summary>
    /// The next weekday: the Monday after.
    /// </summary>
    NextWeekday,
}
