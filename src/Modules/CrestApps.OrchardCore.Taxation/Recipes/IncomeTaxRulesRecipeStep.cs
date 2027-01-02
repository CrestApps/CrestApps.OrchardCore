using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Json.Schema;

namespace CrestApps.OrchardCore.Taxation.Recipes;

/// <summary>
/// Imports income tax rules, matched by id and then by tax code and first day (a dated version).
/// </summary>
internal sealed class IncomeTaxRulesRecipeStep : CatalogRecipeStep<IncomeTaxRule>
{
    public const string EntriesName = "Rules";

    private readonly IIncomeTaxRuleManager _manager;

    public IncomeTaxRulesRecipeStep(IIncomeTaxRuleManager manager)
        : base(TaxationConstants.IncomeTaxRulesRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<IncomeTaxRule> FindExistingAsync(string id, JsonObject data)
    {
        if (await base.FindExistingAsync(id, data) is { } byId)
        {
            return byId;
        }

        var code = data["TaxCode"]?.GetValue<string>()?.Trim().ToUpperInvariant();
        var from = data["EffectiveFrom"]?.GetValue<string>();

        return string.IsNullOrEmpty(code)
            ? null
            : (await _manager.ListAsync()).FirstOrDefault(rule => rule.TaxCode == code && rule.EffectiveFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) == from);
    }
}

/// <summary>
/// Describes the "IncomeTaxRules" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class IncomeTaxRulesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => TaxationConstants.IncomeTaxRulesRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(TaxationConstants.IncomeTaxRulesRecipeStepName).Description("Recipe step discriminator. Must be 'IncomeTaxRules'.")),
                (IncomeTaxRulesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The rule's 26-character id; omit it to match by tax code and first day, or create one.")),
                            ("Name", Text("What a statement shows.")),
                            ("TaxCode", Text("The tax's code, the same for every dated version, such as US-CA-SIT or CA-CPP.")),
                            ("Jurisdiction", Text("The jurisdiction, such as US, US-CA, CA or CA-QC.")),
                            ("CollectedBy", Text("The jurisdiction whose registration covers the tax when it isn't the rule's own, such as CA for a province's tax the CRA collects.")),
                            ("ExceptJurisdictions", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("Jurisdictions whose people the rule doesn't apply to, such as CA-QC for the Canada Pension Plan. For a country's tax not by place of work: places whose own tax replaces it for the work done there, once the payer is registered there, such as US-PR for US-FIT.")),
                            ("ByPlaceOfWork", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Match the jurisdiction by where the person works when that is known, never by where they live (Canada's province of employment).")),
                            ("Residency", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Any", "Resident", "Nonresident").Description("Whose home or place of work a rule below a country applies to: Any (default), Resident (home in the jurisdiction) or Nonresident (works there, home not there).")),
                            ("ExclusiveGroup", Text("A group of rules of which only one applies to a person: the applicable one with the lowest GroupPriority, such as US-MI-CITY for Michigan's city taxes.")),
                            ("GroupPriority", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The rule's place in its ExclusiveGroup; lower wins.")),
                            ("ElectionsFrom", Text("The jurisdiction whose election the rule reads when it isn't its own, such as US-MI for a Michigan city that takes the state certificate's exemptions.")),
                            ("IncomeKinds", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Employment", "Contractor", "Pension", "Other")).Description("The kinds of income the rule applies to; empty for employment income (or contractor payments for ContractorWithholding).")),
                            ("Category", Text("The tax category whose income is taxed: IncomeTax, SocialInsurance, Unemployment or one a country pack adds.")),
                            ("Payer", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Employee", "Employer").Description("Who pays.")),
                            ("Source", Text("The kind of rule, which decides the fields its editor shows: FlatRate, ShareOfTax, TaxTable, FixedAmount, or one a country pack adds, such as UnitedStatesFormW4, UnitedStatesStateCertificate, CanadaFederal, CanadaProvincial or QuebecTP1015. Omitted, it comes from the method and the share.")),
                            ("Method", Text("A Taxation calculation method (Percentage, FixedAmount, TaxTable, Progressive or Threshold) or a withholding method a country pack adds, such as UnitedStatesFormW4, UnitedStatesStateCertificate, CanadaFederal, CanadaProvincial or QuebecTP1015.")),
                            ("Rate", Number("The rate as a percent, such as 6.2.")),
                            ("PayerValue", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(IncomeTaxPayerValueKinds.All.ToArray()).Description("The kind of value each payer has for this tax, keyed by TaxCode: Rate (its own percent replaces Rate on a flat rate rule, such as an unemployment insurance rate), Multiplier (its own multiplier replaces ShareMultiplier on a share of another tax, such as a reduced EI employer rate), HourlyAmount (its own amount for each hour replaces HourlyAmount) or PaidShare (the percent of the employee's tax the payer pays itself). Omit it when the rule's own amounts always apply.")),
                            ("NewPayerValue", Number("The value the agency gives a new payer, such as a new employer's rate: shown where payers' values are entered, never used in a calculation.")),
                            ("RateFromRegistration", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Obsolete: true reads as PayerValue Rate.")),
                            ("FixedAmount", Number("The fixed amount.")),
                            ("TaxTableId", Text("The id of a Taxation tax table (rates in its rows are fractions).")),
                            ("WageBase", Number("The most income taxed in a calendar year.")),
                            ("WageThreshold", Number("The income of a calendar year above which the tax starts; only the part over it is taxed (such as CPP2 above the first ceiling).")),
                            ("YearlyExemption", Number("An amount of a year's income never taxed, taken off each pay in proportion to the periods of a year, such as the CPP basic exemption.")),
                            ("YearlyMaximum", Number("The most tax taken in a calendar year, such as a contribution's maximum.")),
                            ("ProratedByMonths", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("The tax is owed for the months between ContributionsFrom and ContributionsTo of the person's election: YearlyMaximum and WageThreshold are then those months' part of the year's, and nothing is taken outside them.")),
                            ("MaximumSharedWith", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The codes of taxes on the same earnings that count toward YearlyMaximum, each at this rule's rate, such as CA-QC-QPP for CA-CPP.")),
                            ("ThresholdIncomeOf", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("With ProratedByMonths: the codes of the taxes whose income of the year counts toward WageThreshold.")),
                            ("ExemptionAllowance", Number("For a flat rate rule: what each exemption claimed (Exemptions of the election of ElectionsFrom, or of the rule's own jurisdiction) lowers a year's income by, such as a city's 600.")),
                            ("DeductedTaxCodes", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("For UnitedStatesStateCertificate: the codes of the employee's taxes of the same pay deducted from the income withheld on, up to the DeductedTaxesLimit parameter, such as US-SS-EE, US-MED-EE and US-MED-ADD.")),
                            ("CreditedTaxCodes", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("For UnitedStatesFormW4: the codes of the employee's taxes of the same pay taken off this tax, such as US-MP-WST, the wage and salary tax of the Northern Mariana Islands.")),
                            ("ShareOfTaxCode", Text("The code of another tax of the same pay this rule is a share of, such as the employer's share of a contribution.")),
                            ("ShareMultiplier", Number("How many times that tax the rule takes, such as 1.4 for the employer's EI premium.")),
                            ("Tables", new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("A withholding method's Taxation tax table ids, by the method's key (for UnitedStatesFormW4: Single, MarriedFilingJointly, HeadOfHousehold and each with .Step2; for UnitedStatesStateCertificate: Brackets).")),
                            ("Parameters", new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(new JsonSchemaBuilder().Type(SchemaValueType.Number)).Description("A withholding method's amounts, by the method's key (for UnitedStatesFormW4: AdjustmentMarriedFilingJointly, Adjustment and NonresidentAlienAddition; for UnitedStatesStateCertificate, all yearly and optional: NoTaxThreshold, StandardDeduction, HeadOfHouseholdDeduction, FirstExemption, AdditionalExemption, SpecialExemption and DeductedTaxesLimit).")),
                            ("Annualize", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Work the tax out on a year's wages.")),
                            ("UsesElections", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Apply the person's election: exempt, allowances, extra withholding.")),
                            ("AllowanceAmount", Number("What one allowance lowers a year's wages by.")),
                            ("SupplementalRate", Number("The flat rate, as a percent, of supplemental wages.")),
                            ("SupplementalExcessRate", Number("The rate, as a percent, of a year's supplemental wages above SupplementalExcessThreshold, whatever the method.")),
                            ("SupplementalExcessThreshold", Number("The supplemental wages of a calendar year above which SupplementalExcessRate applies.")),
                            ("SupplementalRates", new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(new JsonSchemaBuilder().Type(SchemaValueType.Number)).Description("The flat rate, as a percent, of one kind of supplemental wages, by the pay code's kind, such as Bonus or Commission; the other kinds take SupplementalRate.")),
                            ("SupplementalBasis", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<IncomeTaxSupplementalBasis>()).Description("How supplemental wages paid apart are withheld on when no flat rate is used: Period (default, with the regular pay of the period), Year (with a year of the regular pay) or Alone (on their own, without allowances).")),
                            ("ResidentCredit", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<IncomeTaxResidentCredit>()).Description("What the state a person lives in does with wages another state withholds on: None, Difference (it takes what is left after the other state's tax) or NotWithheld (it doesn't withhold on them). On a city's rule, it is about another city of the same state.")),
                            ("ResidentCreditMaximumShare", Number("With a ResidentCredit of Difference on a flat rate rule: the most of this tax, as a percent of it, the other place's tax takes off, such as 50 in Michigan's cities.")),
                            ("PaymentThreshold", Number("What a payer pays a person in a calendar year before anything is withheld; the payment that reaches it is withheld on in full, such as backup withholding.")),
                            ("WeeklyMaximum", Number("The most tax for a week of work, such as a disability program's weekly limit.")),
                            ("HourlyAmount", Number("An amount for each hour worked, such as a workers' benefit fund assessment.")),
                            ("QuarterlyAmount", Number("An amount taken once a calendar quarter, on the last pay of the quarter, such as a workers' compensation fee.")),
                            ("WeeklyAmount", Number("An amount for each week of the pay period, such as a city's service fee.")),
                            ("MonthlyAmount", Number("An amount taken once a calendar month, such as a city's occupational privilege tax.")),
                            ("MonthlyThreshold", Number("The pay of a calendar month from which MonthlyAmount is owed; any pay when left out.")),
                            ("MinimumEmployees", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Description("The fewest employees an employer has for the rule to apply.")),
                            ("MaximumEmployees", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Description("The most employees an employer has for the rule to apply.")),
                            ("Program", Text("The program the tax pays for, which an employer with a private plan or an exemption leaves out by name, such as US-CT-PFML.")),
                            ("SourceId", Text("The id of the official document the figures were read from, in the register that ships with the rules.")),
                            ("SourcePage", Text("Where in the document the figures are, such as 12, 14.")),
                            ("Evidence", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<IncomeTaxEvidence>()).Description("How far the shipped figures were compared with official publications: None, Entered (typed in from the source), Compared (every published amount or example matches, or is a listed exception), Checked (cases the builder never saw match too) or Reviewed (a payroll professional signed them off).")),
                            ("EffectiveFrom", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The first pay date the rule applies to.")),
                            ("EffectiveTo", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The last pay date, or null.")),
                            ("EndsForGood", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("The tax was repealed or replaced: nothing follows its last day. Without it, a pay run after the last day stops until a version for the next days is added.")),
                            ("Enabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the rule is in use.")),
                            ("VerifiedBy", Text("Who checked the rule against the agency's publications. Kept only with VerifiedUtc; any later change clears both.")),
                            ("VerifiedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When the rule was checked (UTC); omit it to import the rule as not verified.")),
                            ("VerificationSource", Text("What the rule was checked against, such as Michigan Form 446 (2026).")))
                        .Required("TaxCode", "Jurisdiction", "EffectiveFrom")
                        .AdditionalProperties(true))
                    .Description("The tax rules to create, or update by id or by tax code and first day.")))
            .Required("name", IncomeTaxRulesRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Number(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description(description);
}
