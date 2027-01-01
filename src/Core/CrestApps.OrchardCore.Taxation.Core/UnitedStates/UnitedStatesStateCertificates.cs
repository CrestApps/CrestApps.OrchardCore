using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Localization;
using Fields = CrestApps.OrchardCore.Taxation.Core.UnitedStates.UnitedStatesStateFormulaFields;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The withholding certificate of each state that has its own (such as Virginia's VA-4 or California's DE 4), with the
/// lines a person fills in, in the form's words. The values are what <see cref="UnitedStatesStateFormulaWithholdingMethod"/>
/// reads; a state not listed keeps the general certificate (<see cref="UnitedStatesStateCertificateFields"/>).
/// </summary>
public static class UnitedStatesStateCertificates
{
    /// <summary>The value of a filing status for "Married, but withhold at the higher single rate".</summary>
    public const string MarriedAtSingleRate = "MarriedSingleRate";


    private const string Single = UnitedStatesIncomeTax.FilingStatuses.Single;
    private const string Married = "Married";
    private const string MarriedSeparate = "MarriedSeparate";
    private const string HeadOfHousehold = UnitedStatesIncomeTax.FilingStatuses.HeadOfHousehold;
    private const string Exemptions = UnitedStatesStateCertificateFields.Exemptions;
    private const string SpecialExemptions = UnitedStatesStateCertificateFields.SpecialExemptions;

    /// <summary>
    /// Creates the field set of every state that has its own certificate.
    /// </summary>
    /// <returns>The field sets.</returns>
    public static IReadOnlyList<ElectionFieldSet> Create() =>
    [
        State("AL", LocalizationSource.Create("Form A-4 (Alabama)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Exemption claimed", typeof(UnitedStatesStateCertificates)),
                ("0", LocalizationSource.Create("0: no personal exemption", typeof(UnitedStatesStateCertificates))),
                ("S", LocalizationSource.Create("S: single", typeof(UnitedStatesStateCertificates))),
                ("MS", LocalizationSource.Create("MS: married filing separately", typeof(UnitedStatesStateCertificates))),
                ("M", LocalizationSource.Create("M: married, exemption for both", typeof(UnitedStatesStateCertificates))),
                ("H", LocalizationSource.Create("H: head of family", typeof(UnitedStatesStateCertificates)))),
            Count("Dependents", LocalizationSource.Create("Dependents (other than the spouse)", typeof(UnitedStatesStateCertificates)))),
        State("AR", LocalizationSource.Create("Form AR4EC (Arkansas)", typeof(UnitedStatesStateCertificates)),
            Count(Exemptions, LocalizationSource.Create("Total exemptions", typeof(UnitedStatesStateCertificates)))),
        State("AZ", LocalizationSource.Create("Form A-4 (Arizona)", typeof(UnitedStatesStateCertificates)),
            Choice(Fields.WithholdingRate, LocalizationSource.Create("Percent withheld", typeof(UnitedStatesStateCertificates)),
                ("0.5", LocalizationSource.Create("0.5%", typeof(UnitedStatesStateCertificates))),
                ("1.0", LocalizationSource.Create("1.0%", typeof(UnitedStatesStateCertificates))),
                ("1.5", LocalizationSource.Create("1.5%", typeof(UnitedStatesStateCertificates))),
                ("2.0", LocalizationSource.Create("2.0%", typeof(UnitedStatesStateCertificates))),
                ("2.5", LocalizationSource.Create("2.5%", typeof(UnitedStatesStateCertificates))),
                ("3.0", LocalizationSource.Create("3.0%", typeof(UnitedStatesStateCertificates))),
                ("3.5", LocalizationSource.Create("3.5%", typeof(UnitedStatesStateCertificates))))),
        State("CA", LocalizationSource.Create("Form DE 4 (California)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Filing status", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single or married (with two or more incomes)", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married (one income)", typeof(UnitedStatesStateCertificates))),
                (HeadOfHousehold, LocalizationSource.Create("Head of household", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Regular withholding allowances (line 1a)", typeof(UnitedStatesStateCertificates))),
            Count("EstimatedDeductions", LocalizationSource.Create("Allowances from estimated deductions (line 1b)", typeof(UnitedStatesStateCertificates)))),
        State("CO", LocalizationSource.Create("Form DR 0004 (Colorado; without it, the federal Form W-4 is read)", typeof(UnitedStatesStateCertificates)),
            Amount(Fields.DeductionAmount, LocalizationSource.Create("Deduction allowance a year (line 2)", typeof(UnitedStatesStateCertificates))),
            Amount(Fields.CreditAmount, LocalizationSource.Create("Tax credit allowance a year (line 3 of a form from 2027 or later)", typeof(UnitedStatesStateCertificates)))),
        State("CT", LocalizationSource.Create("Form CT-W4 (Connecticut)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Withholding code (line 1)", typeof(UnitedStatesStateCertificates)),
                ("A", LocalizationSource.Create("A", typeof(UnitedStatesStateCertificates))),
                ("B", LocalizationSource.Create("B", typeof(UnitedStatesStateCertificates))),
                ("C", LocalizationSource.Create("C", typeof(UnitedStatesStateCertificates))),
                ("D", LocalizationSource.Create("D", typeof(UnitedStatesStateCertificates))),
                ("E", LocalizationSource.Create("E", typeof(UnitedStatesStateCertificates))),
                ("F", LocalizationSource.Create("F", typeof(UnitedStatesStateCertificates)))),
            Amount(Fields.ReducedWithholding, LocalizationSource.Create("Reduced withholding each pay period (line 3)", typeof(UnitedStatesStateCertificates)))),
        State("DE", LocalizationSource.Create("Form DE-W4 (Delaware)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Filing status", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married filing jointly", typeof(UnitedStatesStateCertificates))),
                (MarriedSeparate, LocalizationSource.Create("Married filing separately", typeof(UnitedStatesStateCertificates))),
                (MarriedAtSingleRate, LocalizationSource.Create("Married, but withhold at the higher single rate", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Personal exemptions (allowances)", typeof(UnitedStatesStateCertificates)))),
        State("GA", LocalizationSource.Create("Form G-4 (Georgia)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Marital status (line 3)", typeof(UnitedStatesStateCertificates)),
                ("A", LocalizationSource.Create("A: single", typeof(UnitedStatesStateCertificates))),
                ("B", LocalizationSource.Create("B: married filing separately, or jointly with both spouses working", typeof(UnitedStatesStateCertificates))),
                ("C", LocalizationSource.Create("C: married filing jointly, one spouse working", typeof(UnitedStatesStateCertificates))),
                ("D", LocalizationSource.Create("D: head of household", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Total allowances (line 7)", typeof(UnitedStatesStateCertificates)))),
        State("HI", LocalizationSource.Create("Form HW-4 (Hawaii)", typeof(UnitedStatesStateCertificates)),
            MaritalStatus(),
            Count(Fields.Allowances, LocalizationSource.Create("Allowances (line 4)", typeof(UnitedStatesStateCertificates)))),
        State("IA", LocalizationSource.Create("Form IA W-4 (Iowa)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Filing status", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Other (including single)", typeof(UnitedStatesStateCertificates))),
                (HeadOfHousehold, LocalizationSource.Create("Head of household", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married filing jointly", typeof(UnitedStatesStateCertificates))),
                ("SurvivingSpouse", LocalizationSource.Create("Qualifying surviving spouse", typeof(UnitedStatesStateCertificates)))),
            Amount(Fields.CreditAmount, LocalizationSource.Create("Total allowances in dollars (line 7)", typeof(UnitedStatesStateCertificates))),
            Count(Fields.Allowances, LocalizationSource.Create("Allowances, on a form from 2023 or earlier", typeof(UnitedStatesStateCertificates)))),
        State("ID", LocalizationSource.Create("Form ID W-4 (Idaho)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Withholding status", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("A: single", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("B: married", typeof(UnitedStatesStateCertificates))),
                (MarriedAtSingleRate, LocalizationSource.Create("C: married, but withhold at the single rate", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Allowances (line 1)", typeof(UnitedStatesStateCertificates)))),
        State("IL", LocalizationSource.Create("Form IL-W-4 (Illinois)", typeof(UnitedStatesStateCertificates)),
            Count(Fields.Allowances, LocalizationSource.Create("Basic allowances (line 1)", typeof(UnitedStatesStateCertificates))),
            Count("AdditionalAllowances", LocalizationSource.Create("Additional allowances (line 2)", typeof(UnitedStatesStateCertificates)))),
        State("IN", LocalizationSource.Create("Form WH-4 (Indiana)", typeof(UnitedStatesStateCertificates)),
            Count(Exemptions, LocalizationSource.Create("Personal exemptions (line 5)", typeof(UnitedStatesStateCertificates))),
            Count("AdditionalDependents", LocalizationSource.Create("Additional exemptions for qualifying dependents (line 6)", typeof(UnitedStatesStateCertificates))),
            Count("FirstTimeDependents", LocalizationSource.Create("Dependents claimed for the first time (line 7)", typeof(UnitedStatesStateCertificates))),
            Count("AdoptedChildren", LocalizationSource.Create("Adopted qualifying dependents (line 8)", typeof(UnitedStatesStateCertificates))),
            new ElectionField(Fields.LocalCode, LocalizationSource.Create("County code: of residence on January 1, or of employment when the person lives outside Indiana (01 to 92)", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Text),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":" + "US-IN-COUNTY", LocalizationSource.Create("Extra county withholding each pay period (line 10)", typeof(UnitedStatesStateCertificates)))),
        State("KS", LocalizationSource.Create("Form K-4 (Kansas)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Allowance rate (line 3)", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Joint", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Total allowances (line 4)", typeof(UnitedStatesStateCertificates)))),
        State("KY", LocalizationSource.Create("Form K-4 (Kentucky)", typeof(UnitedStatesStateCertificates))),
        State("LA", LocalizationSource.Create("Form L-4 (Louisiana)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Standard deduction (line 3)", typeof(UnitedStatesStateCertificates)),
                ("None", LocalizationSource.Create("No deduction", typeof(UnitedStatesStateCertificates))),
                ("SingleOrSeparate", LocalizationSource.Create("Single or married filing separately", typeof(UnitedStatesStateCertificates))),
                ("MarriedOrHeadOfHousehold", LocalizationSource.Create("Married filing jointly, qualifying surviving spouse or head of household", typeof(UnitedStatesStateCertificates)))),
            Amount(Fields.ReducedWithholding, LocalizationSource.Create("Reduced withholding each pay period (line 7, a decrease)", typeof(UnitedStatesStateCertificates)))),
        State("MA", LocalizationSource.Create("Form M-4 (Massachusetts)", typeof(UnitedStatesStateCertificates)),
            Count(Exemptions, LocalizationSource.Create("Total exemptions (line 4)", typeof(UnitedStatesStateCertificates))),
            new ElectionField(UnitedStatesStateCertificateFields.HeadOfHousehold, LocalizationSource.Create("Head of household (box A)", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Boolean),
            Count(SpecialExemptions, LocalizationSource.Create("Blind: 1 for the person or the spouse, 2 for both (boxes B and C)", typeof(UnitedStatesStateCertificates)))),
        State("MD", LocalizationSource.Create("Form MW507 (Maryland)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Rate", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married (surviving spouse or unmarried head of household) rate", typeof(UnitedStatesStateCertificates))),
                (MarriedAtSingleRate, LocalizationSource.Create("Married, but withhold at the single rate", typeof(UnitedStatesStateCertificates))),
                ("NonreciprocalState", LocalizationSource.Create("Resident who works in Delaware or another state without an agreement", typeof(UnitedStatesStateCertificates)))),
            Count(Exemptions, LocalizationSource.Create("Total exemptions (line 1)", typeof(UnitedStatesStateCertificates))),
            new ElectionField(Fields.LocalCode, LocalizationSource.Create("County of residence, or NONRESIDENT", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Text)),
        State("ME", LocalizationSource.Create("Form W-4ME (Maine)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Status (box 3)", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single or head of household", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married", typeof(UnitedStatesStateCertificates))),
                (MarriedAtSingleRate, LocalizationSource.Create("Married, but withhold at the higher single rate", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Number of allowances", typeof(UnitedStatesStateCertificates)))),
        State("MN", LocalizationSource.Create("Form W-4MN (Minnesota)", typeof(UnitedStatesStateCertificates)),
            MaritalStatus(),
            Count(Fields.Allowances, LocalizationSource.Create("Minnesota allowances (line 1)", typeof(UnitedStatesStateCertificates)))),
        State("MO", LocalizationSource.Create("Form MO W-4 (Missouri)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Filing status (line 1)", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single, married and the spouse works, or married filing separately", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married (the spouse does not work)", typeof(UnitedStatesStateCertificates))),
                (HeadOfHousehold, LocalizationSource.Create("Head of household", typeof(UnitedStatesStateCertificates)))),
            Amount(Fields.FixedWithholding, LocalizationSource.Create("Reduced withholding: withheld instead of the calculation (line 3)", typeof(UnitedStatesStateCertificates)))),
        State("MS", LocalizationSource.Create("Form 89-350 (Mississippi)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Marital status", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("1: single", typeof(UnitedStatesStateCertificates))),
                ("MarriedSpouseNotEmployed", LocalizationSource.Create("2(a): married, spouse not employed", typeof(UnitedStatesStateCertificates))),
                ("MarriedSpouseEmployed", LocalizationSource.Create("2(b): married, spouse employed", typeof(UnitedStatesStateCertificates))),
                (HeadOfHousehold, LocalizationSource.Create("3: head of family", typeof(UnitedStatesStateCertificates)))),
            Amount(Fields.DeductionAmount, LocalizationSource.Create("Total exemption claimed in dollars (line 6)", typeof(UnitedStatesStateCertificates)))),
        State("MT", LocalizationSource.Create("Form MW-4 (Montana)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Filing status (line 1)", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single or married filing separately", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married filing jointly or qualifying surviving spouse", typeof(UnitedStatesStateCertificates))),
                (HeadOfHousehold, LocalizationSource.Create("Head of household", typeof(UnitedStatesStateCertificates))),
                (MarriedAtSingleRate, LocalizationSource.Create("Married filing jointly with both spouses working (line 2)", typeof(UnitedStatesStateCertificates)))),
            Amount(Fields.FixedWithholding, LocalizationSource.Create("Withheld instead of the calculation (line 4)", typeof(UnitedStatesStateCertificates)))),
        State("NC", LocalizationSource.Create("Form NC-4 (North Carolina)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Filing status", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single or married filing separately", typeof(UnitedStatesStateCertificates))),
                (HeadOfHousehold, LocalizationSource.Create("Head of household", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married filing jointly or surviving spouse", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Total allowances (line 1)", typeof(UnitedStatesStateCertificates)))),
        State("ND", LocalizationSource.Create("North Dakota (reads the federal Form W-4)", typeof(UnitedStatesStateCertificates))),
        State("NE", LocalizationSource.Create("Form W-4N (Nebraska)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Marital status", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married filing jointly or qualifying widow or widower", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Total allowances (line 1)", typeof(UnitedStatesStateCertificates))),
            new ElectionField(Fields.LowerAmountDocumented, LocalizationSource.Create("Documents on file allow less than the least withholding", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Boolean) { ByPayer = true }),
        State("NJ", LocalizationSource.Create("Form NJ-W4 (New Jersey)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Filing status (line 2)", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married or civil union couple, joint", typeof(UnitedStatesStateCertificates))),
                (MarriedSeparate, LocalizationSource.Create("Married or civil union partner, separate", typeof(UnitedStatesStateCertificates))),
                (HeadOfHousehold, LocalizationSource.Create("Head of household", typeof(UnitedStatesStateCertificates))),
                ("SurvivingSpouse", LocalizationSource.Create("Qualifying widow or widower, or surviving civil union partner", typeof(UnitedStatesStateCertificates)))),
            Choice(Fields.RateTable, LocalizationSource.Create("Rate table letter (line 3)", typeof(UnitedStatesStateCertificates)),
                ("A", LocalizationSource.Create("A", typeof(UnitedStatesStateCertificates))),
                ("B", LocalizationSource.Create("B", typeof(UnitedStatesStateCertificates))),
                ("C", LocalizationSource.Create("C", typeof(UnitedStatesStateCertificates))),
                ("D", LocalizationSource.Create("D", typeof(UnitedStatesStateCertificates))),
                ("E", LocalizationSource.Create("E", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Total allowances (line 4)", typeof(UnitedStatesStateCertificates)))),
        State("NM", LocalizationSource.Create("New Mexico (reads the federal Form W-4)", typeof(UnitedStatesStateCertificates))),
        State("NY", LocalizationSource.Create("Form IT-2104 (New York)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Marital status", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Single or head of household", typeof(UnitedStatesStateCertificates))),
                (Married, LocalizationSource.Create("Married", typeof(UnitedStatesStateCertificates))),
                (MarriedAtSingleRate, LocalizationSource.Create("Married, but withhold at the higher single rate", typeof(UnitedStatesStateCertificates)))),
            Count(Fields.Allowances, LocalizationSource.Create("Allowances for New York State and Yonkers (line 1)", typeof(UnitedStatesStateCertificates))),
            Count(Fields.Allowances + ":US-NY-NYC", LocalizationSource.Create("Allowances for New York City (line 2)", typeof(UnitedStatesStateCertificates))),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":US-NY-NYC", LocalizationSource.Create("Extra New York City withholding each pay period (line 4)", typeof(UnitedStatesStateCertificates))),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":US-NY-YONKERS", LocalizationSource.Create("Extra Yonkers withholding each pay period (line 5)", typeof(UnitedStatesStateCertificates)))),
        State("OH", LocalizationSource.Create("Form IT 4 (Ohio)", typeof(UnitedStatesStateCertificates)),
            Count(Fields.Allowances, LocalizationSource.Create("Total exemptions (line 4)", typeof(UnitedStatesStateCertificates))),
            new ElectionField(Fields.LocalCode, LocalizationSource.Create("School district number (four digits)", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Text),
            new ElectionField(Fields.WorkLocalCode, LocalizationSource.Create("Municipality where the person works: its five-digit FIPS code or JEDD number; 00000 for a place outside any", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Text)),
        State("OK", LocalizationSource.Create("Form OK-W-4 (Oklahoma)", typeof(UnitedStatesStateCertificates)),
            MaritalStatus(),
            Count(Fields.Allowances, LocalizationSource.Create("Total allowances (line 5)", typeof(UnitedStatesStateCertificates)))),
        State("OR", LocalizationSource.Create("Form OR-W-4 (Oregon)", typeof(UnitedStatesStateCertificates)),
            MaritalStatus(),
            Count(Fields.Allowances, LocalizationSource.Create("Allowances", typeof(UnitedStatesStateCertificates))),
            new ElectionField(UnitedStatesStateCertificateFields.Exempt + ":US-OR-METRO", LocalizationSource.Create("Metro tax: opted out, or an amount of their own (Metro and Multnomah OPT form)", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Boolean),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":US-OR-METRO", LocalizationSource.Create("Metro tax: amount each pay period", typeof(UnitedStatesStateCertificates))),
            new ElectionField(UnitedStatesStateCertificateFields.Exempt + ":US-OR-MULTNOMAH", LocalizationSource.Create("Multnomah County tax: opted out, or an amount of their own", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Boolean),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":US-OR-MULTNOMAH", LocalizationSource.Create("Multnomah County tax: amount each pay period", typeof(UnitedStatesStateCertificates)))),
        State("PA", LocalizationSource.Create("Residency Certification Form (Pennsylvania local taxes)", typeof(UnitedStatesStateCertificates)),
            new ElectionField(Fields.LocalCode, LocalizationSource.Create("Home political subdivision (PSD) code, six digits; 880000 for a person who lives outside Pennsylvania", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Text),
            new ElectionField(Fields.WorkLocalCode, LocalizationSource.Create("Work location political subdivision (PSD) code, six digits", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Text),
            new ElectionField(UnitedStatesStateCertificateFields.Exempt + ":US-PA-LST", LocalizationSource.Create("No local services tax: exemption certificate on file, or withheld by another employer", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Boolean)),
        State("PR", LocalizationSource.Create("Form 499 R-4.1 (Puerto Rico)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Personal exemption (part A)", typeof(UnitedStatesStateCertificates)),
                ("IndividualComplete", LocalizationSource.Create("Individual, complete", typeof(UnitedStatesStateCertificates))),
                ("None", LocalizationSource.Create("None", typeof(UnitedStatesStateCertificates))),
                ("MarriedComplete", LocalizationSource.Create("Married, complete", typeof(UnitedStatesStateCertificates))),
                ("MarriedHalf", LocalizationSource.Create("Married, half, or optional computation", typeof(UnitedStatesStateCertificates)))),
            Count("Veteran", LocalizationSource.Create("Additional veteran exemption (1 for yes)", typeof(UnitedStatesStateCertificates))),
            Count("Dependents", LocalizationSource.Create("Dependents, complete exemption", typeof(UnitedStatesStateCertificates))),
            Count("JointCustodyDependents", LocalizationSource.Create("Dependents, joint custody", typeof(UnitedStatesStateCertificates))),
            Count(Fields.Allowances, LocalizationSource.Create("Allowances (line C.3)", typeof(UnitedStatesStateCertificates)))),
        State("RI", LocalizationSource.Create("Form RI W-4 (Rhode Island)", typeof(UnitedStatesStateCertificates)),
            Count(Fields.Allowances, LocalizationSource.Create("Allowances (line 1)", typeof(UnitedStatesStateCertificates)))),
        State("SC", LocalizationSource.Create("Form SC W-4 (South Carolina)", typeof(UnitedStatesStateCertificates)),
            MaritalStatus(),
            Count(Fields.Allowances, LocalizationSource.Create("Total allowances", typeof(UnitedStatesStateCertificates)))),
        State("UT", LocalizationSource.Create("Utah (reads the federal Form W-4)", typeof(UnitedStatesStateCertificates))),
        State("VA", LocalizationSource.Create("Form VA-4 (Virginia)", typeof(UnitedStatesStateCertificates)),
            Count(Exemptions, LocalizationSource.Create("Personal and dependent exemptions (line 1a)", typeof(UnitedStatesStateCertificates))),
            Count(SpecialExemptions, LocalizationSource.Create("Exemptions for age and blindness (line 1b)", typeof(UnitedStatesStateCertificates)))),
        State("WI", LocalizationSource.Create("Form WT-4 (Wisconsin)", typeof(UnitedStatesStateCertificates)),
            MaritalStatus(),
            Count(Exemptions, LocalizationSource.Create("Total exemptions (line 1d)", typeof(UnitedStatesStateCertificates)))),
        State("WV", LocalizationSource.Create("Form IT-104 (West Virginia)", typeof(UnitedStatesStateCertificates)),
            Status(LocalizationSource.Create("Withholding rate", typeof(UnitedStatesStateCertificates)),
                (Single, LocalizationSource.Create("Two earners, or two or more jobs", typeof(UnitedStatesStateCertificates))),
                ("OneEarner", LocalizationSource.Create("Lower rate: one earner with one job (line 5)", typeof(UnitedStatesStateCertificates)))),
            Count(Exemptions, LocalizationSource.Create("Total exemptions (line 4)", typeof(UnitedStatesStateCertificates)))),
    ];

    private static ElectionFieldSet State(string state, LocalizationSource form, params ElectionField[] fields)
    {
        var set = new ElectionFieldSet
        {
            Jurisdiction = UnitedStatesIncomeTax.Jurisdiction + "-" + state,
            DisplayName = form,
        };

        foreach (var field in fields)
        {
            set.Fields.Add(field);
        }

        if (UnitedStatesReciprocity.All.Any(agreement => agreement.Work == set.Jurisdiction))
        {
            set.Fields.Add(new ElectionField(IncomeTaxReciprocityOptions.CertificateFieldName, LocalizationSource.Create("Certificate of nonresidence on file (lives in a state with an agreement)", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Boolean));
        }

        set.Fields.Add(Amount(UnitedStatesStateCertificateFields.ExtraWithholding, LocalizationSource.Create("Extra withholding each pay period", typeof(UnitedStatesStateCertificates))));
        set.Fields.Add(new ElectionField(UnitedStatesStateCertificateFields.Exempt, LocalizationSource.Create("Exempt from withholding", typeof(UnitedStatesStateCertificates)), ElectionFieldKind.Boolean));

        return set;
    }

    private static ElectionField MaritalStatus()
        => Status(LocalizationSource.Create("Marital status", typeof(UnitedStatesStateCertificates)), (Single, LocalizationSource.Create("Single", typeof(UnitedStatesStateCertificates))), (Married, LocalizationSource.Create("Married", typeof(UnitedStatesStateCertificates))), (MarriedAtSingleRate, LocalizationSource.Create("Married, but withhold at the higher single rate", typeof(UnitedStatesStateCertificates))));

    private static ElectionField Status(LocalizationSource label, params (string Value, LocalizationSource Label)[] choices)
        => Choice(Fields.FilingStatus, label, choices);

    private static ElectionField Choice(string name, LocalizationSource label, params (string Value, LocalizationSource Label)[] choices)
        => new(name, label, ElectionFieldKind.Choice)
        {
            Choices = [.. choices.Select(choice => (choice.Value, choice.Label))],
        };

    private static ElectionField Count(string name, LocalizationSource label)
        => new(name, label, ElectionFieldKind.Integer);

    private static ElectionField Amount(string name, LocalizationSource label)
        => new(name, label, ElectionFieldKind.Amount);
}
