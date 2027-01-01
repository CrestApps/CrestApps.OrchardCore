using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// What a country or a state asks of an employer who hires: the days it gives to report a new hire, and how long a person
/// must have been away to be one again. A state with no days on record has no due date.
/// </summary>
public sealed class NewHireReportingRule : CatalogItem
{
    /// <summary>
    /// Gets or sets the country or state, such as US or US-CA.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the calendar days from the hire to the last day to report it, or <see langword="null"/>.
    /// </summary>
    public int? Days { get; set; }

    /// <summary>
    /// Gets or sets the days a person must have been away to be reported again when they return, or
    /// <see langword="null"/>. It is read from the country's rule.
    /// </summary>
    public int? DaysAway { get; set; }

    /// <summary>
    /// Gets or sets the first day of the rule, or <see langword="null"/> when it has none.
    /// </summary>
    public DateOnly? FirstDay { get; set; }

    /// <summary>
    /// Gets or sets the last day of the rule, or <see langword="null"/>.
    /// </summary>
    public DateOnly? LastDay { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the rule comes from, in the source register.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets where in the document it is.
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

    /// <summary>
    /// Gets whether the rule is in effect on a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool AppliesOn(DateOnly day)
        => (FirstDay is null || FirstDay <= day) && (LastDay is null || LastDay >= day);
}
