namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A final pay statement whose taxes were worked out again with the income tax rules in effect now, and differ.
/// </summary>
public sealed class PayTaxCheck
{
    /// <summary>
    /// Gets or sets the statement.
    /// </summary>
    public string StatementId { get; set; }

    /// <summary>
    /// Gets or sets the statement's number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the employer.
    /// </summary>
    public string EmployerId { get; set; }

    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the person's name, as the statement printed it.
    /// </summary>
    public string EmployeeName { get; set; }

    /// <summary>
    /// Gets or sets the pay date.
    /// </summary>
    public DateOnly PayDate { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the taxes that differ, the person's first.
    /// </summary>
    public IList<PayTaxDifference> Taxes { get; set; } = [];

    /// <summary>
    /// Gets or sets why a tax could not be worked out again, such as a rule that is still missing.
    /// </summary>
    public IList<string> Problems { get; set; } = [];

    /// <summary>
    /// Gets or sets the decision to leave the taxes as they are, or <see langword="null"/>.
    /// </summary>
    public PayTaxReviewDecision Left { get; set; }

    /// <summary>
    /// Gets or sets the returns that were filed with this pay: they may need an amended return.
    /// </summary>
    public IList<PayrollFiling> FiledReturns { get; set; } = [];

    /// <summary>
    /// Gets what is missing of the person's taxes.
    /// </summary>
    public decimal EmployeeMissing
        => Taxes.Where(tax => tax.Payer == PayLinePayer.Employee).Sum(tax => tax.Missing);

    /// <summary>
    /// Gets what is missing of the employer's own taxes.
    /// </summary>
    public decimal EmployerMissing
        => Taxes.Where(tax => tax.Payer == PayLinePayer.Employer).Sum(tax => tax.Missing);

    /// <summary>
    /// Gets whether what is left to decide is about the employer's own taxes alone, so nothing can be taken from the person.
    /// </summary>
    public bool IsOfEmployerOnly
        => Taxes.Where(tax => tax.CanCorrect && tax.Open != 0).All(tax => tax.Payer == PayLinePayer.Employer);

    /// <summary>
    /// Gets whether something is left to decide: it can be corrected, no open pay run does it and it isn't left as it is.
    /// </summary>
    public bool IsOpen
        => Left is null && Taxes.Any(tax => tax.CanCorrect && tax.Open != 0);
}
