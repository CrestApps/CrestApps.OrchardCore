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
}
