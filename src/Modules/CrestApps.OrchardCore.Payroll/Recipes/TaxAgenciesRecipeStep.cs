using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Imports the agencies payroll taxes are paid to, matched by id and then by jurisdiction, group and code.
/// </summary>
internal sealed class TaxAgenciesRecipeStep : CatalogRecipeStep<TaxAgency>
{
    public const string EntriesName = "Agencies";

    private readonly ITaxAgencyManager _manager;

    public TaxAgenciesRecipeStep(ITaxAgencyManager manager)
        : base(PayrollConstants.TaxAgenciesRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<TaxAgency> FindExistingAsync(string id, JsonObject data)
    {
        if (await base.FindExistingAsync(id, data) is { } byId)
        {
            return byId;
        }

        var group = Text(nameof(TaxAgency.Group)) ?? TaxLiabilityGroups.Withholding;
        var match = (await _manager.ListAsync()).FirstOrDefault(agency => string.Equals(agency.Jurisdiction, Text(nameof(TaxAgency.Jurisdiction)), StringComparison.OrdinalIgnoreCase)
            && agency.Group == group
            && string.Equals(agency.Code, Text(nameof(TaxAgency.Code)), StringComparison.OrdinalIgnoreCase));

        // The list has copies: the record itself is what is updated.
        return match is null ? null : await _manager.FindByIdAsync(match.ItemId);

        string Text(string name)
            => data[name]?.GetValue<string>()?.Trim() is { Length: > 0 } text ? text : null;
    }
}

/// <summary>
/// Describes the "PayrollTaxAgencies" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class TaxAgenciesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.TaxAgenciesRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.TaxAgenciesRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollTaxAgencies'.")),
                (TaxAgenciesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(Agency())
                    .Description("The agencies to create or update.")))
            .Required("name", TaxAgenciesRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Agency()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                (nameof(TaxAgency.ItemId), Text("The agency's 26-character id; omit it to match by jurisdiction, group and code, or create one.")),
                (nameof(TaxAgency.Name), Text("The agency's name.")),
                (nameof(TaxAgency.Jurisdiction), Text("The jurisdiction, such as US or US-CO.")),
                (nameof(TaxAgency.Code), Text("The agency's code when its taxes are a liability of their own, such as US-CO-FAMLI; omit it for the agency that takes the jurisdiction's other taxes.")),
                (nameof(TaxAgency.Group), Text("The group of taxes: Withholding (the default), Unemployment, FarmWithholding or NonPayrollWithholding.")),
                (nameof(TaxAgency.TaxCodes), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The tax codes the agency takes whatever their category.")),
                (nameof(TaxAgency.EmployerLevy), Flag("Whether it takes a levy only the employer pays, with figures the employer enters for each year.")),
                (nameof(TaxAgency.DefaultSchedule), Text("The deposit schedule of an employer whose registration has none, such as Quarterly.")),
                (nameof(TaxAgency.Holidays), Text("The days that don't count as working days: Weekends (the default), Banking or the calendar of some PayrollTaxHolidays records, such as FederalTax.")),
                (nameof(TaxAgency.MovesToWorkingDay), Flag("Whether a deposit due on a day that isn't a working day is due the next one.")),
                (nameof(TaxAgency.CutAtQuarterEnd), Flag("Whether a deposit period with pay dates of two quarters is two deposits.")),
                (nameof(TaxAgency.NextDayFrom), Amount("The taxes of a deposit period from which they are due the next working day, such as 100000.")),
                (nameof(TaxAgency.ScheduleAfterNextDay), Text("The schedule a monthly depositor follows after a next-day deposit, such as SemiWeekly.")),
                (nameof(TaxAgency.WithReturnBelow), Amount("The taxes of a return period below which they may be paid with the return, such as 2500.")),
                (nameof(TaxAgency.YearlyReturn), Flag("Whether the return is for a year instead of a quarter.")),
                (nameof(TaxAgency.CarriedUpTo), Amount("The amount up to which a quarter's taxes are carried to the next one, such as 500.")),
                (nameof(TaxAgency.NoDueDate), Flag("Whether there is no due date to give, such as an insurer that bills its premium.")),
                (nameof(TaxAgency.Lookback), Lookback()),
                (nameof(TaxAgency.Schedules), new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(Rule()).Description("How the agency's schedules differ from their general meaning, by schedule, such as Monthly.")),
                (nameof(TaxAgency.Source), Text("The id of the official document in the source register.")),
                (nameof(TaxAgency.SourcePage), Text("Where in the document, such as pp. 31-35.")))
            .Required(nameof(TaxAgency.Name), nameof(TaxAgency.Jurisdiction))
            .AdditionalProperties(true);

    private static JsonSchemaBuilder Lookback()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                (nameof(TaxDepositLookback.Period), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(TaxLookbackPeriods.JulyToJune, TaxLookbackPeriods.SecondPrecedingYear).Description("The earlier period whose taxes count.")),
                (nameof(TaxDepositLookback.MonthlyAverage), Flag("Whether the average month counts instead of the total.")),
                (nameof(TaxDepositLookback.Bands), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(TaxDepositLookbackBand.UpTo), Amount("The most the taxes come to; omit it on the last one.")),
                            (nameof(TaxDepositLookbackBand.Schedule), Text("The schedule.")))
                        .Required(nameof(TaxDepositLookbackBand.Schedule)))
                    .Description("The schedules by amount, lowest first.")))
            .Description("How an earlier period's taxes decide the schedule; omit it when the agency assigns it.");

    private static JsonSchemaBuilder Rule()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                (nameof(TaxDepositRule.PartEnds), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.Integer)).Description("The last days of a month's parts but the last one, such as 7, 14 and 21.")),
                (nameof(TaxDepositRule.WeekEndsOn), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<DayOfWeek>()).Description("The last day of a week, for a weekly schedule.")),
                (nameof(TaxDepositRule.Due), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(Due("A due date.")).Description("When a deposit is due: one for every period, or one for each part of a month.")),
                (nameof(TaxDepositRule.QuarterEndDue), Due("When the deposit of a quarter's last month is due, when it differs.")),
                (nameof(TaxDepositRule.YearEndDue), Due("When the deposit of December is due, when it differs.")),
                (nameof(TaxDepositRule.Above), Amount("The amount a period's taxes must be more than for a deposit of their own.")),
                (nameof(TaxDepositRule.AfterPayrollFrom), Amount("The taxes since the last deposit from which they are due after the pay date.")));

    private static JsonSchemaBuilder Due(string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                (nameof(TaxDepositDue.Day), Whole("The day of the month.")),
                (nameof(TaxDepositDue.LastDay), Flag("Whether it is the month's last day.")),
                (nameof(TaxDepositDue.Months), Whole("How many months after the period's month the day is in: 1 (the default) for the next one, 0 for the same one.")),
                (nameof(TaxDepositDue.Days), Whole("How many days after the period.")),
                (nameof(TaxDepositDue.WorkingDays), Whole("How many working days after the period.")))
            .Description(description);

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Flag(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description(description);

    private static JsonSchemaBuilder Amount(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number).Description(description);

    private static JsonSchemaBuilder Whole(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description(description);
}
