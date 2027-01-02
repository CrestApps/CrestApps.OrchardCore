namespace CrestApps.OrchardCore.Taxation.Services;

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

    /// <summary>A person claims to be exempt, and the site has no certificate of the jurisdiction to say until when.</summary>
    public const string NoCertificate = "NoCertificate";

    /// <summary>The site's list of the taxes to expect in a country is empty, so a missing tax couldn't be noticed.</summary>
    public const string NoExpectedTaxes = "NoExpectedTaxes";

    /// <summary>The rule lacks a rate its method needs for the payment.</summary>
    public const string NoParameter = "NoParameter";

    /// <summary>The rule takes the payer's own rate and the payer has none.</summary>
    public const string NoPayerValue = "NoPayerValue";

    /// <summary>The tax goes by where the person lives or works, and that isn't known.</summary>
    public const string NoPlaceOfWork = "NoPlaceOfWork";

    /// <summary>A tax the site is expected to have has no rule at all on this site.</summary>
    public const string NoRuleForJurisdiction = "NoRuleForJurisdiction";

    /// <summary>No income tax provider is set up for a payer registered where a country pack covers the taxes.</summary>
    public const string NoProvider = "NoProvider";
}
