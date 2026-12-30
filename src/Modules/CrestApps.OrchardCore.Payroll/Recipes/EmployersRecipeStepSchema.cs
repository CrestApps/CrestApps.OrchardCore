using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Describes the "PayrollEmployers" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class EmployersRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.EmployersRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        var rate = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("EffectiveFrom", Text("The first day of the value, yyyy-MM-dd.")),
                ("Rate", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The value: a percent such as 2.7 for a tax that takes a rate, or a multiplier such as 1.2 for one that takes a multiplier.")))
            .Required("EffectiveFrom", "Rate");

        var taxValue = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("TaxCode", Text("The code of the income tax rule the value is for, such as US-TX-SUI, CA-QC-HSF or CA-EI-ER.")),
                ("Rates", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(rate).Description("The values the agency assigned, each from a day on.")))
            .Required("TaxCode");

        var exception = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Jurisdiction", Text("The jurisdiction whose taxes are calculated elsewhere, such as US-CA.")),
                ("TaxCode", Text("One tax of the jurisdiction, such as US-CA-SDI; omit it for all of them.")),
                ("Reason", Text("Who calculates the tax and why it isn't calculated here.")),
                ("LastDay", Text("The last pay date it covers, yyyy-MM-dd.")),
                ("RecordedBy", Text("Who recorded it.")),
                ("RecordedUtc", Text("When it was recorded; omit it for now.")))
            .Required("Jurisdiction", "Reason", "LastDay");

        var headcount = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Jurisdiction", Text("The jurisdiction, such as US-WA, or a country for the whole business.")),
                ("EffectiveFrom", Text("The first pay date the number applies to, yyyy-MM-dd.")),
                ("Employees", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The number of people, counted the way the agency counts them.")))
            .Required("Jurisdiction", "EffectiveFrom", "Employees");

        var plan = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Program", Text("The program it replaces, as the income tax rule names it, such as US-CT-PFML, or a tax code.")),
                ("Approval", Text("The approval, such as its number, or the insurer.")),
                ("EffectiveFrom", Text("The first pay date it covers, yyyy-MM-dd.")),
                ("EffectiveTo", Text("The last pay date it covers, yyyy-MM-dd, or null.")))
            .Required("Program", "Approval", "EffectiveFrom");

        var registration = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Jurisdiction", Text("The jurisdiction, such as US or US-CA.")),
                ("Agency", Text("The tax agency.")),
                ("AccountId", Text("The employer's account id with the agency.")),
                ("DepositFrequency", Text("How often taxes are deposited: Monthly, SemiWeekly, Quarterly, QuarterlyMidMonth, TwiceMonthly, FourTimesMonthly, EighthMonthly, Weekly, EarlyMonthly, WithinThreeDays, WithinFiveDays, Federal (with each federal deposit) or Annual.")),
                ("CombinedReturnRegistrationId", Text("The id of the sales tax registration whose return also reports the withholding of this jurisdiction; empty when the withholding has its own return.")),
                ("Categories", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The tax categories the registration covers when the employer has several in one jurisdiction, such as IncomeTax or Unemployment; empty for any.")),
                ("Rates", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(rate).Description("Obsolete: rates are kept by tax code in TaxValues. A registration's rates move to the taxes whose rules take each payer's rate from that registration.")))
            .Required("Jurisdiction");

        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.EmployersRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollEmployers'.")),
                (EmployersRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The employer's 26-character id; omit it to match by name or create one.")),
                            ("Name", Text("The name the employer is known by, unique.")),
                            ("LegalName", Text("The legal name printed on statements, checks and forms.")),
                            ("ClosedYears", RecordSchemaBuilders.ListOf(new JsonSchemaBuilder().Type(SchemaValueType.Integer), "The years closed at year end: no pay run with a pay date in them is opened or processed.")),
                            ("TaxId", Text("The employer's own tax id, such as its employer identification number.")),
                            ("Address", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("The address printed on statements and checks: AddressLine1, AddressLine2, City, Region (the state or province code, such as TX), PostalCode, Country (two letters).")),
                            ("LogoPath", Text("The logo, a path in the media library.")),
                            ("CountryPack", Text("The country pack, such as US.")),
                            ("Currency", Text("The three-letter currency people are paid in.")),
                            ("FundingBankAccountId", Text("The id of the employer's bank account pay is sent from.")),
                            ("SignatoryName", Text("The name printed as the signatory of checks.")),
                            ("SignatoryTitle", Text("The signatory's title.")),
                            ("ContactName", Text("The payroll contact's name.")),
                            ("ContactEmail", Text("The payroll contact's email.")),
                            ("ContactPhone", Text("The payroll contact's phone.")),
                            ("Registrations", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(registration).Description("The employer's tax registrations.")),
                            ("TaxValues", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(taxValue).Description("The values the agencies assigned the employer for taxes whose rule takes each payer's own value, by tax code: an unemployment insurance rate or a reduced EI multiplier.")),
                            ("TaxExceptions", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(exception).Description("The taxes calculated outside this site until a day: a pay run that misses one shows a warning instead of stopping.")),
                            ("Headcounts", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(headcount).Description("How many people the employer has in a jurisdiction, for contributions that go by its size.")),
                            ("PrivatePlans", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(plan).Description("The approved private plans that replace a state's program.")),
                            ("WorkJurisdictions", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The tax jurisdictions where the employer's people work when their pay profile names no work site team (or the team has none), such as US-MI and US-MI-DETROIT.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Active", "Inactive").Description("Whether the employer runs payroll.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object).Description("Module settings, such as UnitedStatesEmployerSettings with Form944Years, the years the Internal Revenue Service told the employer to file Form 944, IndustryCode, the six digits of its NAICS code, TexasCountyCode, the three digits of the county most Texas employees work in, and TexasEmployeesOutsideCounty.")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The employers to create, or update by id or name.")))
            .Required("name", EmployersRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);
}
