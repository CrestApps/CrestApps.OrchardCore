using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Describes the "PayrollPayProfiles" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class PayProfilesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.PayProfilesRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        var election = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Jurisdiction", Text("The jurisdiction, such as US.")),
                ("EffectiveFrom", Text("The first day, yyyy-MM-dd.")),
                ("Values", new JsonSchemaBuilder().Type(SchemaValueType.Object).Description("The values of the jurisdiction's election fields, by name.")))
            .Required("Jurisdiction", "EffectiveFrom");
        var row = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Method", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("BankAccount", "Check")),
                ("BankAccountId", Text("The person's bank account, for a deposit.")),
                ("Split", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Amount", "Percent", "Remainder")),
                ("Amount", new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null)),
                ("Percent", new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null)));

        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.PayProfilesRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollPayProfiles'.")),
                (PayProfilesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The profile's id; omit it to match by staff member and employer.")),
                            ("StaffMemberId", Text("The staff member paid.")),
                            ("EmployeeNumber", Text("The staff member's employee number, instead of the id.")),
                            ("EmployerId", Text("The employer.")),
                            ("EmployerName", Text("The employer's name, instead of the id.")),
                            ("PayScheduleId", Text("The pay schedule.")),
                            ("PayScheduleName", Text("The pay schedule's name, instead of the id.")),
                            ("WorkerType", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Employee", "Contractor")),
                            ("OvertimeStatus", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("NonExempt", "Exempt")),
                            ("BackupWithholding", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether a contractor's payments are withheld on.")),
                            ("WithholdFromFirstPayment", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether a contractor withheld on is withheld on from the first payment of a year, whatever the year's reporting amount.")),
                            ("Tipped", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the person is paid a tipped wage, made up to the minimum wage when tips fall short.")),
                            ("TippedOccupationCodes", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The occupation codes of the person's tips on a year's statement, such as a W-2's box 14b: up to two of three digits, 000 for one whose tips don't qualify.")),
                            ("ExemptFromFederalOvertime", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the federal overtime rule doesn't cover the person, so none of their overtime is reported as qualified.")),
                            ("FarmWorker", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the person does farm work, whose federal taxes are deposited and filed on Form 943.")),
                            ("OccupationCode", Text("The code of the person's job in the Standard Occupational Classification, such as 43-3031, for a state whose wage report asks for it.")),
                            ("WorkAreaCode", Text("The code of the area the person works in, from the state's own list, for a state whose wage report asks for it.")),
                            ("Gender", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Unspecified", "Female", "Male").Description("The person's gender, for a state whose wage report asks for it.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Active", "OnLeave", "Terminated")),
                            ("TaxId", Text("The person's tax id in clear, protected with this site's keys on import. Only in a file exported with sensitive data.")),
                            ("LegalName", Text("The legal name, when it differs.")),
                            ("HomeAddress", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("The home address.")),
                            ("Residences", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object)
                                .Properties(
                                    ("FirstDay", Text("The first day the person lived there, yyyy-MM-dd; 0001-01-01 for the address before the first move.")),
                                    ("Address", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("The address.")))).Description("Where the person lived from each day on, when they moved.")),
                            ("UnemploymentJurisdiction", Text("The state whose unemployment insurance covers the person, such as US-NV; null for the state they work in.")),
                            ("ExemptPrograms", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The tax programs the person is approved to be exempt from, such as US-WA-LTC.")),
                            ("WorkSiteTeamId", Text("The work site team.")),
                            ("Elections", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(election).Description("The tax elections, kept as history.")),
                            ("Distribution", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(row).Description("How net pay is split; the last row takes the remainder.")),
                            ("DefaultAllocation", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("DepartmentTeamId, SiteTeamId, ActivityCode, Job.")),
                            ("RetroPayFrom", Text("The first day retro pay may reach, yyyy-MM-dd.")),
                            ("NewHireReports", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object)
                                .Properties(
                                    ("HiredOn", Text("The hire reported, by its day, yyyy-MM-dd.")),
                                    ("ReportedOn", Text("The day it was reported, yyyy-MM-dd.")),
                                    ("Reference", Text("The state's confirmation number.")),
                                    ("ReportedBy", Text("The user who marked it.")),
                                    ("MarkedUtc", Text("When it was marked, in UTC.")),
                                    ("RemovedUtc", Text("When the mark was taken back or replaced, in UTC; null while it stands.")),
                                    ("RemovedBy", Text("The user who took the mark back or replaced it.")))).Description("The hires that were reported to the state by hand.")))
                        .AdditionalProperties(true))
                    .Description("The pay profiles to create or update.")))
            .Required("name", PayProfilesRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);
}

/// <summary>
/// Describes the "PayrollPayItems" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class PayItemsRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.PayItemsRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.PayItemsRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollPayItems'.")),
                (PayItemsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The item's id.")),
                            ("ProfileId", Text("The pay profile.")),
                            ("PayCodeId", Text("The pay code.")),
                            ("PayCode", Text("The pay code's code, instead of the id.")),
                            ("Amount", Number("The amount each period, or null for a percent.")),
                            ("Percent", Number("The percent of gross pay, or null for an amount.")),
                            ("StartDate", Text("The first day, yyyy-MM-dd.")),
                            ("EndDate", Text("The last day, yyyy-MM-dd, or null.")),
                            ("EmployerMatchPercent", Number("The percent the employer matches.")),
                            ("EmployerMatchLimitPercent", Number("The most the employer matches, as a percent of gross pay.")),
                            ("Goal", Number("The total to reach.")),
                            ("PaidTowardGoal", Number("How much was paid toward the goal.")),
                            ("PeriodMaximum", Number("The most taken in a period.")),
                            ("YearMaximum", Number("The most taken in a year.")),
                            ("ArrearsBalance", Number("What is owed.")),
                            ("Note", Text("A note.")))
                        .Required("ProfileId", "StartDate")
                        .AdditionalProperties(true))
                    .Description("The pay items to create or update.")))
            .Required("name", PayItemsRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

    private static JsonSchemaBuilder Number(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description(description);
}
