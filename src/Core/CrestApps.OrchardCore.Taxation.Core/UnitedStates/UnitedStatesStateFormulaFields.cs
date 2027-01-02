using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The names of the certificate fields the state formula reads. For a city or county tax that reads the state's
/// certificate, <c>Name:Jurisdiction</c> (such as <c>Allowances:US-NY-NYC</c>) is that tax's own line.
/// </summary>
public static class UnitedStatesStateFormulaFields
{
    /// <summary>The filing status or certificate code.</summary>
    public const string FilingStatus = "FilingStatus";

    /// <summary>The rate table chosen in place of the filing status's.</summary>
    public const string RateTable = "RateTable";

    /// <summary>The allowances claimed.</summary>
    public const string Allowances = UnitedStatesStateCertificateFields.Allowances;

    /// <summary>The dollars of exemptions or deductions a year, for a certificate that claims an amount.</summary>
    public const string DeductionAmount = "DeductionAmount";

    /// <summary>The dollars of allowances taken from the year's tax, for a certificate that claims an amount of tax.</summary>
    public const string CreditAmount = "CreditAmount";

    /// <summary>The percent of wages the person chose to have withheld.</summary>
    public const string WithholdingRate = "WithholdingRate";

    /// <summary>The amount withheld each pay in place of the calculation.</summary>
    public const string FixedWithholding = "FixedWithholding";

    /// <summary>The amount withheld less each pay.</summary>
    public const string ReducedWithholding = "ReducedWithholding";

    /// <summary>Whether the person gave documents that allow less than the state's least withholding.</summary>
    public const string LowerAmountDocumented = "LowerAmountDocumented";

    /// <summary>The code of the county or other local place whose rate is withheld with the state's.</summary>
    public const string LocalCode = IncomeTaxLocalCodes.HomeField;

    /// <summary>The code of the local place a person works in, whose rate or amount is withheld.</summary>
    public const string WorkLocalCode = IncomeTaxLocalCodes.WorkField;
}
