using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A legal holiday that moves a tax deposit, as a rule that gives its day in any year: a day of a month, or the nth
/// weekday of one.
/// </summary>
public sealed class TaxHoliday : CatalogItem
{
    /// <summary>
    /// Gets or sets the calendar the holiday is of, such as <see cref="TaxHolidays.FederalTax"/>. An agency names the
    /// calendar it follows (<see cref="TaxAgency.Holidays"/>).
    /// </summary>
    public string Calendar { get; set; }

    /// <summary>
    /// Gets or sets the name, such as Labor Day.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the month, from 1 to 12.
    /// </summary>
    public int Month { get; set; }

    /// <summary>
    /// Gets or sets the day of the month, or <see langword="null"/> when the holiday is a weekday of the month.
    /// </summary>
    public int? Day { get; set; }

    /// <summary>
    /// Gets or sets the weekday, or <see langword="null"/> when the holiday is a day of the month.
    /// </summary>
    public DayOfWeek? Weekday { get; set; }

    /// <summary>
    /// Gets or sets which one of the month's weekdays it is, from 1 to 4, or 5 for the last one.
    /// </summary>
    public int? Week { get; set; }

    /// <summary>
    /// Gets or sets the day it is observed on when it falls on a weekend.
    /// </summary>
    public TaxHolidayObservance Observance { get; set; }

    /// <summary>
    /// Gets or sets the number of years between two of them, counted from <see cref="FirstYear"/>, or
    /// <see langword="null"/> for every year.
    /// </summary>
    public int? EveryYears { get; set; }

    /// <summary>
    /// Gets or sets the first year it is a holiday, or <see langword="null"/> when it always has been.
    /// </summary>
    public int? FirstYear { get; set; }

    /// <summary>
    /// Gets or sets the last year it is a holiday, or <see langword="null"/>.
    /// </summary>
    public int? LastYear { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the holiday comes from, in the source register.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets where in the document it is, such as p. 31.
    /// </summary>
    public string SourcePage { get; set; }

    /// <summary>
    /// Gets or sets when the record was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the record was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
