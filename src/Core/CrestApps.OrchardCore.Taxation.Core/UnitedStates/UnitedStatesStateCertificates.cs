using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Localization;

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

    /// <summary>
    /// The names of the certificate fields the state formula reads. For a city or county tax that reads the state's
    /// certificate, <c>Name:Jurisdiction</c> (such as <c>Allowances:US-NY-NYC</c>) is that tax's own line.
    /// </summary>
    public static class Fields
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
        State("AL", "Form A-4 (Alabama)", Status("Exemption claimed", ("0", "0: no personal exemption"), ("S", "S: single"), ("MS", "MS: married filing separately"), ("M", "M: married, exemption for both"), ("H", "H: head of family")), Count("Dependents", "Dependents (other than the spouse)")),
        State("AR", "Form AR4EC (Arkansas)", Count(Exemptions, "Total exemptions")),
        State("AZ", "Form A-4 (Arizona)", Choice(Fields.WithholdingRate, "Percent withheld", ("0.5", "0.5%"), ("1.0", "1.0%"), ("1.5", "1.5%"), ("2.0", "2.0%"), ("2.5", "2.5%"), ("3.0", "3.0%"), ("3.5", "3.5%"))),
        State("CA", "Form DE 4 (California)", Status("Filing status", (Single, "Single or married (with two or more incomes)"), (Married, "Married (one income)"), (HeadOfHousehold, "Head of household")), Count(Fields.Allowances, "Regular withholding allowances (line 1a)"), Count("EstimatedDeductions", "Allowances from estimated deductions (line 1b)")),
        State("CT", "Form CT-W4 (Connecticut)", Status("Withholding code (line 1)", ("A", "A"), ("B", "B"), ("C", "C"), ("D", "D"), ("E", "E"), ("F", "F")), Amount(Fields.ReducedWithholding, "Reduced withholding each pay period (line 3)")),
        State("DE", "Form DE-W4 (Delaware)", Status("Filing status", (Single, "Single"), (Married, "Married filing jointly"), (MarriedSeparate, "Married filing separately"), (MarriedAtSingleRate, "Married, but withhold at the higher single rate")), Count(Fields.Allowances, "Personal exemptions (allowances)")),
        State("GA", "Form G-4 (Georgia)", Status("Marital status (line 3)", ("A", "A: single"), ("B", "B: married filing separately, or jointly with both spouses working"), ("C", "C: married filing jointly, one spouse working"), ("D", "D: head of household")), Count(Fields.Allowances, "Total allowances (line 7)")),
        State("HI", "Form HW-4 (Hawaii)", MaritalStatus(), Count(Fields.Allowances, "Allowances (line 4)")),
        State("IA", "Form IA W-4 (Iowa)", Status("Filing status", (Single, "Other (including single)"), (HeadOfHousehold, "Head of household"), (Married, "Married filing jointly"), ("SurvivingSpouse", "Qualifying surviving spouse")), Amount(Fields.CreditAmount, "Total allowances in dollars (line 7)"), Count(Fields.Allowances, "Allowances, on a form from 2023 or earlier")),
        State("ID", "Form ID W-4 (Idaho)", Status("Withholding status", (Single, "A: single"), (Married, "B: married"), (MarriedAtSingleRate, "C: married, but withhold at the single rate")), Count(Fields.Allowances, "Allowances (line 1)")),
        State("IL", "Form IL-W-4 (Illinois)", Count(Fields.Allowances, "Basic allowances (line 1)"), Count("AdditionalAllowances", "Additional allowances (line 2)")),
        State("IN", "Form WH-4 (Indiana)",
            Count(Exemptions, "Personal exemptions (line 5)"),
            Count("AdditionalDependents", "Additional exemptions for qualifying dependents (line 6)"),
            Count("FirstTimeDependents", "Dependents claimed for the first time (line 7)"),
            Count("AdoptedChildren", "Adopted qualifying dependents (line 8)"),
            new ElectionField(Fields.LocalCode, Text("County code: of residence on January 1, or of employment when the person lives outside Indiana (01 to 92)"), ElectionFieldKind.Text),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":" + "US-IN-COUNTY", "Extra county withholding each pay period (line 10)")),
        State("KS", "Form K-4 (Kansas)", Status("Allowance rate (line 3)", (Single, "Single"), (Married, "Joint")), Count(Fields.Allowances, "Total allowances (line 4)")),
        State("LA", "Form L-4 (Louisiana)", Status("Standard deduction (line 3)", ("None", "No deduction"), ("SingleOrSeparate", "Single or married filing separately"), ("MarriedOrHeadOfHousehold", "Married filing jointly, qualifying surviving spouse or head of household")), Amount(Fields.ReducedWithholding, "Reduced withholding each pay period (line 7, a decrease)")),
        State("MD", "Form MW507 (Maryland)", Status("Rate", (Single, "Single"), (Married, "Married (surviving spouse or unmarried head of household) rate"), (MarriedAtSingleRate, "Married, but withhold at the single rate"), ("NonreciprocalState", "Resident who works in Delaware or another state without an agreement")), Count(Exemptions, "Total exemptions (line 1)"), new ElectionField(Fields.LocalCode, Text("County of residence, or NONRESIDENT"), ElectionFieldKind.Text)),
        State("MN", "Form W-4MN (Minnesota)", MaritalStatus(), Count(Fields.Allowances, "Minnesota allowances (line 1)")),
        State("MO", "Form MO W-4 (Missouri)", Status("Filing status (line 1)", (Single, "Single, married and the spouse works, or married filing separately"), (Married, "Married (the spouse does not work)"), (HeadOfHousehold, "Head of household")), Amount(Fields.FixedWithholding, "Reduced withholding: withheld instead of the calculation (line 3)")),
        State("MS", "Form 89-350 (Mississippi)", Status("Marital status", (Single, "1: single"), ("MarriedSpouseNotEmployed", "2(a): married, spouse not employed"), ("MarriedSpouseEmployed", "2(b): married, spouse employed"), (HeadOfHousehold, "3: head of family")), Amount(Fields.DeductionAmount, "Total exemption claimed in dollars (line 6)")),
        State("MT", "Form MW-4 (Montana)", Status("Filing status (line 1)", (Single, "Single or married filing separately"), (Married, "Married filing jointly or qualifying surviving spouse"), (HeadOfHousehold, "Head of household"), (MarriedAtSingleRate, "Married filing jointly with both spouses working (line 2)")), Amount(Fields.FixedWithholding, "Withheld instead of the calculation (line 4)")),
        State("NC", "Form NC-4 (North Carolina)", Status("Filing status", (Single, "Single or married filing separately"), (HeadOfHousehold, "Head of household"), (Married, "Married filing jointly or surviving spouse")), Count(Fields.Allowances, "Total allowances (line 1)")),
        State("ND", "North Dakota (reads the federal Form W-4)"),
        State("NE", "Form W-4N (Nebraska)", Status("Marital status", (Single, "Single"), (Married, "Married filing jointly or qualifying widow or widower")), Count(Fields.Allowances, "Total allowances (line 1)"), new ElectionField(Fields.LowerAmountDocumented, Text("Documents on file allow less than the least withholding"), ElectionFieldKind.Boolean)),
        State("NJ", "Form NJ-W4 (New Jersey)",
            Status("Filing status (line 2)", (Single, "Single"), (Married, "Married or civil union couple, joint"), (MarriedSeparate, "Married or civil union partner, separate"), (HeadOfHousehold, "Head of household"), ("SurvivingSpouse", "Qualifying widow or widower, or surviving civil union partner")),
            Choice(Fields.RateTable, "Rate table letter (line 3)", ("A", "A"), ("B", "B"), ("C", "C"), ("D", "D"), ("E", "E")),
            Count(Fields.Allowances, "Total allowances (line 4)")),
        State("NM", "New Mexico (reads the federal Form W-4)"),
        State("NY", "Form IT-2104 (New York)",
            Status("Marital status", (Single, "Single or head of household"), (Married, "Married"), (MarriedAtSingleRate, "Married, but withhold at the higher single rate")),
            Count(Fields.Allowances, "Allowances for New York State and Yonkers (line 1)"),
            Count(Fields.Allowances + ":US-NY-NYC", "Allowances for New York City (line 2)"),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":US-NY-NYC", "Extra New York City withholding each pay period (line 4)"),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":US-NY-YONKERS", "Extra Yonkers withholding each pay period (line 5)")),
        State("OH", "Form IT 4 (Ohio)", Count(Fields.Allowances, "Total exemptions (line 4)"), new ElectionField(Fields.LocalCode, Text("School district number (four digits)"), ElectionFieldKind.Text)),
        State("OK", "Form OK-W-4 (Oklahoma)", MaritalStatus(), Count(Fields.Allowances, "Total allowances (line 5)")),
        State("OR", "Form OR-W-4 (Oregon)", MaritalStatus(), Count(Fields.Allowances, "Allowances"),
            new ElectionField(UnitedStatesStateCertificateFields.Exempt + ":US-OR-METRO", Text("Metro tax: opted out, or an amount of their own (Metro and Multnomah OPT form)"), ElectionFieldKind.Boolean),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":US-OR-METRO", "Metro tax: amount each pay period"),
            new ElectionField(UnitedStatesStateCertificateFields.Exempt + ":US-OR-MULTNOMAH", Text("Multnomah County tax: opted out, or an amount of their own"), ElectionFieldKind.Boolean),
            Amount(UnitedStatesStateCertificateFields.ExtraWithholding + ":US-OR-MULTNOMAH", "Multnomah County tax: amount each pay period")),
        State("PA", "Residency Certification Form (Pennsylvania local taxes)",
            new ElectionField(Fields.LocalCode, Text("Home political subdivision (PSD) code, six digits; 880000 for a person who lives outside Pennsylvania"), ElectionFieldKind.Text),
            new ElectionField(Fields.WorkLocalCode, Text("Work location political subdivision (PSD) code, six digits"), ElectionFieldKind.Text),
            new ElectionField(UnitedStatesStateCertificateFields.Exempt + ":US-PA-LST", Text("No local services tax: exemption certificate on file, or withheld by another employer"), ElectionFieldKind.Boolean)),
        State("PR", "Form 499 R-4.1 (Puerto Rico)",
            Status("Personal exemption (part A)", ("IndividualComplete", "Individual, complete"), ("None", "None"), ("MarriedComplete", "Married, complete"), ("MarriedHalf", "Married, half, or optional computation")),
            Count("Veteran", "Additional veteran exemption (1 for yes)"),
            Count("Dependents", "Dependents, complete exemption"),
            Count("JointCustodyDependents", "Dependents, joint custody"),
            Count(Fields.Allowances, "Allowances (line C.3)")),
        State("SC", "Form SC W-4 (South Carolina)", MaritalStatus(), Count(Fields.Allowances, "Total allowances")),
        State("VA", "Form VA-4 (Virginia)", Count(Exemptions, "Personal and dependent exemptions (line 1a)"), Count(SpecialExemptions, "Exemptions for age and blindness (line 1b)")),
        State("WI", "Form WT-4 (Wisconsin)", MaritalStatus(), Count(Exemptions, "Total exemptions (line 1d)")),
        State("WV", "Form IT-104 (West Virginia)", Status("Withholding rate", (Single, "Two earners, or two or more jobs"), ("OneEarner", "Lower rate: one earner with one job (line 5)")), Count(Exemptions, "Total exemptions (line 4)")),
    ];

    private static ElectionFieldSet State(string state, string form, params ElectionField[] fields)
    {
        var set = new ElectionFieldSet
        {
            Jurisdiction = UnitedStatesIncomeTax.Jurisdiction + "-" + state,
            DisplayName = Text(form),
        };

        foreach (var field in fields)
        {
            set.Fields.Add(field);
        }

        if (UnitedStatesReciprocity.All.Any(agreement => agreement.Work == set.Jurisdiction))
        {
            set.Fields.Add(new ElectionField(IncomeTaxReciprocityOptions.CertificateFieldName, Text("Certificate of nonresidence on file (lives in a state with an agreement)"), ElectionFieldKind.Boolean));
        }

        set.Fields.Add(Amount(UnitedStatesStateCertificateFields.ExtraWithholding, "Extra withholding each pay period"));
        set.Fields.Add(new ElectionField(UnitedStatesStateCertificateFields.Exempt, Text("Exempt from withholding"), ElectionFieldKind.Boolean));

        return set;
    }

    private static ElectionField MaritalStatus()
        => Status("Marital status", (Single, "Single"), (Married, "Married"), (MarriedAtSingleRate, "Married, but withhold at the higher single rate"));

    private static ElectionField Status(string label, params (string Value, string Label)[] choices)
        => Choice(Fields.FilingStatus, label, choices);

    private static ElectionField Choice(string name, string label, params (string Value, string Label)[] choices)
        => new(name, Text(label), ElectionFieldKind.Choice)
        {
            Choices = [.. choices.Select(choice => (choice.Value, Text(choice.Label)))],
        };

    private static ElectionField Count(string name, string label)
        => new(name, Text(label), ElectionFieldKind.Integer);

    private static ElectionField Amount(string name, string label)
        => new(name, Text(label), ElectionFieldKind.Amount);

    private static LocalizationSource Text(string text)
        => LocalizationSource.Create(text, typeof(UnitedStatesStateCertificates));
}
