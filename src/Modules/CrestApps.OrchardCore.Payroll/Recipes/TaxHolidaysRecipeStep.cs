using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Imports the legal holidays that move a tax deposit, matched by id and then by calendar, name and first year.
/// </summary>
internal sealed class TaxHolidaysRecipeStep : CatalogRecipeStep<TaxHoliday>
{
    public const string EntriesName = "Holidays";

    private readonly ITaxHolidayManager _manager;

    public TaxHolidaysRecipeStep(ITaxHolidayManager manager)
        : base(PayrollConstants.TaxHolidaysRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<TaxHoliday> FindExistingAsync(string id, JsonObject data)
        => await base.FindExistingAsync(id, data)
            ?? (await _manager.ListAsync()).FirstOrDefault(holiday => string.Equals(holiday.Calendar, data[nameof(TaxHoliday.Calendar)]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(holiday.Name, data[nameof(TaxHoliday.Name)]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                && holiday.FirstYear == data[nameof(TaxHoliday.FirstYear)]?.GetValue<int>());
}

/// <summary>
/// Describes the "PayrollTaxHolidays" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class TaxHolidaysRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.TaxHolidaysRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.TaxHolidaysRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollTaxHolidays'.")),
                (TaxHolidaysRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(TaxHoliday.ItemId), Text("The holiday's 26-character id; omit it to match by calendar, name and first year, or create one.")),
                            (nameof(TaxHoliday.Calendar), Text("The calendar, which an agency names in its Holidays, such as FederalTax.")),
                            (nameof(TaxHoliday.Name), Text("The name, such as Labor Day.")),
                            (nameof(TaxHoliday.Month), Whole("The month, 1 to 12.")),
                            (nameof(TaxHoliday.Day), Whole("The day of the month; omit it for a weekday.")),
                            (nameof(TaxHoliday.Weekday), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<DayOfWeek>()).Description("The weekday; omit it for a day of the month.")),
                            (nameof(TaxHoliday.Week), Whole("Which one of the month's weekdays, 1 to 4, or 5 for the last one.")),
                            (nameof(TaxHoliday.Observance), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<TaxHolidayObservance>()).Description("The day it is observed on when it falls on a weekend.")),
                            (nameof(TaxHoliday.EveryYears), Whole("The years between two of them, counted from FirstYear; omit it for every year.")),
                            (nameof(TaxHoliday.FirstYear), Whole("The first year it is a holiday.")),
                            (nameof(TaxHoliday.LastYear), Whole("The last year it is a holiday.")),
                            (nameof(TaxHoliday.Source), Text("The id of the official document in the source register.")),
                            (nameof(TaxHoliday.SourcePage), Text("Where in the document, such as p. 31.")))
                        .Required(nameof(TaxHoliday.Calendar), nameof(TaxHoliday.Name), nameof(TaxHoliday.Month))
                        .AdditionalProperties(true))
                    .Description("The holidays to create or update.")))
            .Required("name", TaxHolidaysRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Whole(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description(description);
}
