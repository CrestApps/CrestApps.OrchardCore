using System.Globalization;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The names of the amounts and tables of the state formula (<see cref="UnitedStatesStateFormulaWithholdingMethod"/>).
/// Each may be given as an amount (<see cref="IncomeTaxRule.Parameters"/>) or as a table by the year's wages
/// (<see cref="IncomeTaxRule.Tables"/>), and each may be narrowed: <c>Name.Status</c> for one filing status or
/// certificate code, <c>Name.Status.3+</c> for that status from three allowances on, and <c>/26</c> at the end for an
/// amount of one of 26 pay periods instead of a year. The most specific one there is applies.
/// </summary>
public static class UnitedStatesStateFormulaKeys
{
    /// <summary>The table of the brackets of a year's taxable wages; with none, the tax is <see cref="Rate"/>.</summary>
    public const string Brackets = "Brackets";

    /// <summary>The percent of the taxable wages, for a tax with one rate.</summary>
    public const string Rate = "Rate";

    /// <summary>
    /// A percent added to the brackets' or the rate, by the local code on the certificate (<c>LocalRate.Code</c>), for a
    /// county's tax withheld with the state's.
    /// </summary>
    public const string LocalRate = "LocalRate";

    /// <summary>The percent of the wages withheld until the person gives a certificate.</summary>
    public const string NoCertificateRate = "NoCertificateRate";

    /// <summary>The percent of the wages withheld when the person chose none, for a state whose certificate chooses one.</summary>
    public const string DefaultChosenRate = "DefaultChosenRate";

    /// <summary>The year's wages at or under which nothing is withheld.</summary>
    public const string NoTaxThreshold = "NoTaxThreshold";

    /// <summary>The year's wages under which nothing is withheld; at the amount itself, tax is withheld.</summary>
    public const string NoTaxBelow = "NoTaxBelow";

    /// <summary>The standard deduction.</summary>
    public const string StandardDeduction = "StandardDeduction";

    /// <summary>The personal exemption of a filing status or certificate code, for a certificate that counts no exemptions.</summary>
    public const string PersonalExemption = "PersonalExemption";

    /// <summary>The percent of the year's wages deducted.</summary>
    public const string PercentDeduction = "PercentDeduction";

    /// <summary>The least the percent deduction is.</summary>
    public const string PercentDeductionMinimum = "PercentDeductionMinimum";

    /// <summary>The most the percent deduction is.</summary>
    public const string PercentDeductionMaximum = "PercentDeductionMaximum";

    /// <summary>The allowances a person must claim to get the percent deduction.</summary>
    public const string PercentDeductionFromAllowances = "PercentDeductionFromAllowances";

    /// <summary>The most of the taxes named by <see cref="IncomeTaxRule.DeductedTaxCodes"/> deducted in a year; with none given, all of them.</summary>
    public const string DeductedTaxesLimit = "DeductedTaxesLimit";

    /// <summary>
    /// What each allowance lowers the year's wages by. <c>Allowance:Field</c> does it for another count on the
    /// certificate, such as <c>Allowance:Dependents</c>.
    /// </summary>
    public const string Allowance = "Allowance";

    /// <summary>What each of the first allowances lowers the year's wages by, when it differs from the others.</summary>
    public const string FirstAllowance = "FirstAllowance";

    /// <summary>How many allowances are first ones; one when not given.</summary>
    public const string FirstAllowances = "FirstAllowances";

    /// <summary>The width of the ranges whose middle replaces the taxable wages.</summary>
    public const string MidpointRange = "MidpointRange";

    /// <summary>The taxable wages from which the exact amount is used instead of the middle of its range.</summary>
    public const string MidpointBelow = "MidpointBelow";

    /// <summary>What the year's tax is rounded to before anything is added or credited, such as 1 for a whole dollar.</summary>
    public const string RoundTaxTo = "RoundTaxTo";

    /// <summary>An amount added to the year's tax, such as the benefit of the lowest rate taken back from high wages.</summary>
    public const string AddedTax = "AddedTax";

    /// <summary>A second amount added to the year's tax (a recapture).</summary>
    public const string Recapture = "Recapture";

    /// <summary>The part of the year's tax credited, as a fraction of it.</summary>
    public const string CreditShare = "CreditShare";

    /// <summary>An amount credited to everyone against the year's tax.</summary>
    public const string Credit = "Credit";

    /// <summary>What each allowance lowers the year's tax by; <c>AllowanceCredit:Field</c> for another count on the certificate.</summary>
    public const string AllowanceCredit = "AllowanceCredit";

    /// <summary>
    /// The percent of the wages under which the tax is compared with <see cref="MinimumShare"/> of what the same person
    /// with <see cref="MinimumAllowances"/> pays.
    /// </summary>
    public const string MinimumCheckRate = "MinimumCheckRate";

    /// <summary>The percent of the reference tax that is the least withheld.</summary>
    public const string MinimumShare = "MinimumShare";

    /// <summary>The allowances of the reference tax.</summary>
    public const string MinimumAllowances = "MinimumAllowances";

    /// <summary>What the pay's tax is rounded to, such as 1 for the nearest whole dollar; cents when not given.</summary>
    public const string RoundTo = "RoundTo";

    /// <summary>1 when the pay's tax is cut off, not rounded, to what it is rounded to.</summary>
    public const string RoundDown = "RoundDown";

    /// <summary>1 when a person with no status of their own on file is withheld on by the federal Form W-4.</summary>
    public const string ReadsFederalForm = "ReadsFederalForm";

    /// <summary>
    /// 1 when nothing is withheld on a person whose federal Form W-4 claims exemption and who gave the state no
    /// certificate of its own.
    /// </summary>
    public const string FederalExemption = "FederalExemption";

    /// <summary>1 when the deduction amount on the certificate, zero included, replaces the standard deduction.</summary>
    public const string DeductionReplacesStandard = "DeductionReplacesStandard";

    /// <summary>1 when the exemptions of the certificate are the allowances, for a form that counts exemptions.</summary>
    public const string ExemptionsAreAllowances = "ExemptionsAreAllowances";
}
