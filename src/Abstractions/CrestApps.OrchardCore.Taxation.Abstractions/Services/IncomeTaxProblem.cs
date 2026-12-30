namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// A tax that may be owed on a payment and was not worked out, such as one whose rule ended before the pay date. It is
/// stronger than a warning: a payroll must not pay the person until it is solved or someone recorded that the tax is
/// worked out elsewhere.
/// </summary>
/// <param name="Code">What went wrong, one of <see cref="IncomeTaxProblemCodes"/>.</param>
/// <param name="TaxCode">The tax's code, or <see langword="null"/> when the problem isn't about one tax.</param>
/// <param name="Jurisdiction">The jurisdiction, such as US or US-MI, or <see langword="null"/>.</param>
/// <param name="Message">What is wrong and how to solve it.</param>
public sealed record IncomeTaxProblem(string Code, string TaxCode, string Jurisdiction, string Message);

/// <summary>
/// The codes of <see cref="IncomeTaxProblem"/>.
/// </summary>
public static class IncomeTaxProblemCodes
{
    /// <summary>The tax's latest rule ended before the pay date.</summary>
    public const string RuleEnded = "RuleEnded";

    /// <summary>The tax table a rule names is missing or not in effect on the pay date.</summary>
    public const string TableNotInEffect = "TableNotInEffect";

    /// <summary>
    /// The tax goes by hours worked, and the payment says none.
    /// </summary>
    public const string NoHours = "NoHours";

    /// <summary>The tax goes by a local code on the person's certificate, such as a county's, and there is none or it isn't known.</summary>
    public const string NoLocalCode = "NoLocalCode";

    /// <summary>The rule takes the payer's own rate and the payer has none.</summary>
    public const string NoPayerValue = "NoPayerValue";

    /// <summary>The tax goes by where the person lives or works, and that isn't known.</summary>
    public const string NoPlaceOfWork = "NoPlaceOfWork";

    /// <summary>A tax a country pack covers has no rule at all on this site.</summary>
    public const string NoRuleForJurisdiction = "NoRuleForJurisdiction";

    /// <summary>No income tax provider is set up for a payer registered where a country pack covers the taxes.</summary>
    public const string NoProvider = "NoProvider";
}
