namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// One tax of a final pay statement that isn't what the income tax rules in effect now come to.
/// </summary>
public sealed class PayTaxDifference
{
    /// <summary>
    /// Gets or sets the tax's code, such as US-SS-EE.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets the tax's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the tax category.
    /// </summary>
    public string TaxCategory { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction whose agency collects the tax, when it isn't the tax's own.
    /// </summary>
    public string RemittedTo { get; set; }

    /// <summary>
    /// Gets or sets whose tax it is.
    /// </summary>
    public PayLinePayer Payer { get; set; }

    /// <summary>
    /// Gets or sets the tax by the rules in effect now.
    /// </summary>
    public decimal Expected { get; set; }

    /// <summary>
    /// Gets or sets the tax recorded: on the statement, and by the adjustments of later final statements.
    /// </summary>
    public decimal Recorded { get; set; }

    /// <summary>
    /// Gets or sets what the adjustments of open pay runs will record.
    /// </summary>
    public decimal Planned { get; set; }

    /// <summary>
    /// Gets or sets the wages the tax is on by the rules in effect now.
    /// </summary>
    public decimal ExpectedWages { get; set; }

    /// <summary>
    /// Gets or sets the wages recorded, on the statement and by adjustments, with what open pay runs will record.
    /// </summary>
    public decimal RecordedWages { get; set; }

    /// <summary>
    /// Gets or sets the wages the tax applies to by the rules in effect now, those above a wage base included.
    /// </summary>
    public decimal ExpectedSubjectWages { get; set; }

    /// <summary>
    /// Gets or sets the wages the pay has a record of for the tax, those above a wage base and in open pay runs included.
    /// </summary>
    public decimal RecordedSubjectWages { get; set; }

    /// <summary>
    /// Gets or sets whether the tax of this pay can still be corrected here: income tax only in the year it was paid.
    /// </summary>
    public bool CanCorrect { get; set; } = true;

    /// <summary>
    /// Gets what is missing, or recorded too much when negative.
    /// </summary>
    public decimal Missing
        => Expected - Recorded;

    /// <summary>
    /// Gets what is missing and not planned in an open pay run.
    /// </summary>
    public decimal Open
        => Missing - Planned;
}
