using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Imports the days to report a new hire, matched by id and then by state and first day.
/// </summary>
internal sealed class NewHireReportingRulesRecipeStep : CatalogRecipeStep<NewHireReportingRule>
{
    public const string EntriesName = "Rules";

    private readonly INewHireReportingRuleManager _manager;

    public NewHireReportingRulesRecipeStep(INewHireReportingRuleManager manager)
        : base(PayrollConstants.NewHireReportingRulesRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<NewHireReportingRule> FindExistingAsync(string id, JsonObject data)
        => await base.FindExistingAsync(id, data)
            ?? (await _manager.ListAsync()).FirstOrDefault(rule => string.Equals(rule.Jurisdiction, data[nameof(NewHireReportingRule.Jurisdiction)]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(rule.FirstDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), data[nameof(NewHireReportingRule.FirstDay)]?.GetValue<string>(), StringComparison.Ordinal));
}

/// <summary>
/// Describes the "PayrollNewHireRules" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class NewHireReportingRulesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.NewHireReportingRulesRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.NewHireReportingRulesRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollNewHireRules'.")),
                (NewHireReportingRulesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(NewHireReportingRule.ItemId), Text("The 26-character id; omit it to match by state and first day, or create one.")),
                            (nameof(NewHireReportingRule.Jurisdiction), Text("The country or state, such as US or US-CA.")),
                            (nameof(NewHireReportingRule.Days), Integer("The calendar days from the hire to the last day to report it.")),
                            (nameof(NewHireReportingRule.DaysAway), Integer("The days a person must have been away to be reported again; on the country's rule.")),
                            (nameof(NewHireReportingRule.FirstDay), Text("The first day, as yyyy-MM-dd; omit it when it always applied.")),
                            (nameof(NewHireReportingRule.LastDay), Text("The last day, as yyyy-MM-dd; omit it while it applies.")),
                            (nameof(NewHireReportingRule.Source), Text("The id of the official document in the source register.")),
                            (nameof(NewHireReportingRule.SourcePage), Text("Where in the document.")))
                        .Required(nameof(NewHireReportingRule.Jurisdiction))
                        .AdditionalProperties(true))
                    .Description("The records to create or update.")))
            .Required("name", NewHireReportingRulesRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Integer(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description(description);
}
