namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A tax recorded now for pay that went out without it, or with the wrong amount: an input of a pay run that pays no
/// salary and no pay item again. The tax and its wages count for the day the corrected statement was paid, so the
/// year's totals, the deposit periods and the returns have them where they belong.
/// </summary>
public sealed class PayTaxAdjustment
{
    /// <summary>
    /// Gets or sets the statement it corrects.
    /// </summary>
    public string StatementId { get; set; }

    /// <summary>
    /// Gets or sets the pay date of the statement it corrects.
    /// </summary>
    public DateOnly PayDate { get; set; }

    /// <summary>
    /// Gets or sets the tax's code, such as US-SS.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets the tax's name, as a pay statement prints it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the tax category, such as SocialInsurance.
    /// </summary>
    public string TaxCategory { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction, such as US.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction whose agency collects the tax, when it isn't the tax's own.
    /// </summary>
    public string RemittedTo { get; set; }

    /// <summary>
    /// Gets or sets whose tax it is: the person's, or the employer's own.
    /// </summary>
    public PayLinePayer Payer { get; set; }

    /// <summary>
    /// Gets or sets the wages the tax is on that no line has yet.
    /// </summary>
    public decimal TaxableWages { get; set; }

    /// <summary>
    /// Gets or sets the wages the tax applies to that the pay has no record of, those above a wage base included, or
    /// <see langword="null"/> when they are the taxable ones.
    /// </summary>
    public decimal? SubjectWages { get; set; }

    /// <summary>
    /// Gets or sets what is taken from the person's pay: less when their net pay is too small, never below zero. A
    /// negative amount gives back what was withheld too much.
    /// </summary>
    public decimal EmployeeAmount { get; set; }

    /// <summary>
    /// Gets or sets what the employer pays: its own tax, or the person's tax it pays for them.
    /// </summary>
    public decimal EmployerAmount { get; set; }
}
