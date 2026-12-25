namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// What a line of an estimate adds to a document line: whether the customer may leave it out, how often a
/// recurring line is billed, the work role and stage a labor line is priced for, what one unit costs, and for a section
/// heading, what accepting turns the section into. Invoices never carry it.
/// </summary>
public sealed class EstimateLineOptions
{
    /// <summary>
    /// Gets or sets whether the customer may leave the line out. On a section heading, the whole section is optional.
    /// </summary>
    public bool Optional { get; set; }

    /// <summary>
    /// Gets or sets whether an optional line, or an optional section, is in the offer. A line that is not optional is
    /// always in it.
    /// </summary>
    public bool Selected { get; set; } = true;

    /// <summary>
    /// Gets or sets how often a <see cref="DocumentLineKind.Recurring"/> line is billed, and for how long.
    /// </summary>
    public EstimateRecurrence Recurrence { get; set; }

    /// <summary>
    /// Gets or sets the work role a <see cref="DocumentLineKind.Labor"/> line is priced for.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the Time Tracker stage a <see cref="DocumentLineKind.Labor"/> line is priced for, or
    /// <see langword="null"/> for none.
    /// </summary>
    public string TimeStageId { get; set; }

    /// <summary>
    /// Gets or sets the price the rate cards gave one hour of a labor line when it was last priced. A typed price other
    /// than it overrides the rate cards.
    /// </summary>
    public decimal? RatedUnitPrice { get; set; }

    /// <summary>
    /// Gets or sets the rate card the price came from, when the rate cards priced the line.
    /// </summary>
    public string RateCardId { get; set; }

    /// <summary>
    /// Gets or sets what one unit costs the business, in the estimate's currency, kept to work out the margin. Never shown
    /// to the customer.
    /// </summary>
    public decimal? UnitCost { get; set; }

    /// <summary>
    /// Gets or sets, on a section heading, the name of the conversion target accepting turns the section into, such as
    /// <c>Agreement</c>; empty for none.
    /// </summary>
    public string ConversionTarget { get; set; }
}

/// <summary>
/// How often a recurring line of an estimate is billed, and for how many months.
/// </summary>
public sealed class EstimateRecurrence
{
    /// <summary>
    /// Gets or sets how often it is billed.
    /// </summary>
    public EstimateRecurringFrequency Frequency { get; set; }

    /// <summary>
    /// Gets or sets how many months it runs, or <see langword="null"/> until it is stopped.
    /// </summary>
    public int? TermMonths { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether its quantity is counted for each period, such as the contacts of an account;
    /// the line's own quantity is what it was when the estimate was made or sent.
    /// </summary>
    public bool IsCounted { get; set; }
}

/// <summary>
/// How often a recurring line of an estimate is billed.
/// </summary>
public enum EstimateRecurringFrequency
{
    /// <summary>
    /// Each month.
    /// </summary>
    Month = 0,

    /// <summary>
    /// Each quarter.
    /// </summary>
    Quarter = 1,

    /// <summary>
    /// Each year.
    /// </summary>
    Year = 2,
}

/// <summary>
/// The totals of an estimate's recurring lines of one frequency.
/// </summary>
public sealed class EstimateRecurringTotal
{
    /// <summary>
    /// Gets or sets how often the lines are billed.
    /// </summary>
    public EstimateRecurringFrequency Frequency { get; set; }

    /// <summary>
    /// Gets or sets the lines' net amount each period.
    /// </summary>
    public decimal Subtotal { get; set; }

    /// <summary>
    /// Gets or sets the lines' tax each period.
    /// </summary>
    public decimal TaxTotal { get; set; }

    /// <summary>
    /// Gets or sets what is billed each period.
    /// </summary>
    public decimal Total { get; set; }
}
