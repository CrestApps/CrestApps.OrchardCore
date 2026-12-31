namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// The values of the choices made when a return is submitted, as TaxBandits names them.
/// </summary>
public static class TaxBanditsChoices
{
    /// <summary>A balance due is paid with the Electronic Federal Tax Payment System.</summary>
    public const string Eftps = "EFTPS";

    /// <summary>A balance due is paid by check or money order.</summary>
    public const string Check = "CHECK_OR_MO";

    /// <summary>An overpayment is applied to the next return.</summary>
    public const string ApplyToNextReturn = "APPLYTORETURN";

    /// <summary>An overpayment is refunded by check.</summary>
    public const string Refund = "REFUND";

    /// <summary>Lines 4a to 4e of Form 940: why payments are exempt from FUTA tax.</summary>
    public static readonly IReadOnlyList<string> ExemptPayments = ["IsFringeBenfs", "IsGrpTermLifeIns", "IsRetrmntOrPension", "IsDepCare", "IsOtherExempt"];

    /// <summary>The states with an unemployment tax of their own, as Form 940 lists them.</summary>
    public static readonly IReadOnlyList<string> UnemploymentStates =
    [
        "AK", "AL", "AR", "AZ", "CA", "CO", "CT", "DC", "DE", "FL", "GA", "HI", "IA", "ID", "IL", "IN", "KS", "KY",
        "LA", "MA", "MD", "ME", "MI", "MN", "MO", "MS", "MT", "NC", "ND", "NE", "NH", "NJ", "NM", "NV", "NY", "OH",
        "OK", "OR", "PA", "PR", "RI", "SC", "SD", "TN", "TX", "UT", "VA", "VI", "VT", "WA", "WI", "WV", "WY",
    ];
}
