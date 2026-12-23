namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// What a line of an estimate adds to a document line: how often a recurring line is billed, and for a
/// section heading, what accepting turns the section into. Invoices never carry it.
/// </summary>
public sealed class EstimateLineOptions
{
    /// <summary>
    /// Gets or sets how often a <see cref="DocumentLineKind.Recurring"/> line is billed, and for how long.
    /// </summary>
    public EstimateRecurrence Recurrence { get; set; }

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
