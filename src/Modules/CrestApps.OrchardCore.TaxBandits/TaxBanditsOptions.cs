namespace CrestApps.OrchardCore.TaxBandits;

/// <summary>
/// The choices made when a return is submitted, kept with the submission.
/// </summary>
public static class TaxBanditsOptions
{
    /// <summary>How a balance due is paid: <c>EFTPS</c> or <c>CHECK_OR_MO</c>.</summary>
    public const string BalancePayment = "TaxBandits.BalancePayment";

    /// <summary>What becomes of an overpayment: <c>APPLYTORETURN</c> or <c>REFUND</c>.</summary>
    public const string Overpayment = "TaxBandits.Overpayment";

    /// <summary>The one state unemployment tax was paid to, on Form 940.</summary>
    public const string UnemploymentState = "TaxBandits.UnemploymentState";

    /// <summary>Why payments are exempt from FUTA tax, on Form 940: the names of the form's boxes, separated by commas.</summary>
    public const string ExemptPayments = "TaxBandits.ExemptPayments";

    /// <summary>The day the mistake was found, on Form 941-X, such as <c>2026-12-15</c>.</summary>
    public const string FoundOn = "TaxBandits.FoundOn";

    /// <summary>Why the amounts change, on line 43 of Form 941-X.</summary>
    public const string Explanation = "TaxBandits.Explanation";

    /// <summary>Whether the Forms W-2 or W-2c were filed or will be, on line 3 of Form 941-X.</summary>
    public const string WageStatementsFiled = "TaxBandits.WageStatementsFiled";

    /// <summary>Whether a line of Form 941-X nets an amount reported too low with one too high (line 41).</summary>
    public const string NetsBoth = "TaxBandits.NetsBoth";

    /// <summary>What becomes of tax reported too high, on Form 941-X: <c>ADJUSTED</c> or <c>CLAIM</c>.</summary>
    public const string OverpaidTax = "TaxBandits.OverpaidTax";

    /// <summary>What happened with the employees' share of it: <c>REPAID</c>, <c>CONSENT</c> or <c>NOTWITHHELD</c>.</summary>
    public const string EmployeeShare = "TaxBandits.EmployeeShare";

    /// <summary>Whether the employer approved TaxBandits on the site of Vermont's Department of Labor.</summary>
    public const string VermontApproved = "TaxBandits.VermontApproved";
}
