using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Imports the pay a state counts differently, matched by id and then by state, tax and first form box.
/// </summary>
internal sealed class PayCodeStateRulesRecipeStep : CatalogRecipeStep<PayCodeStateRule>
{
    public const string EntriesName = "Rules";

    private readonly IPayCodeStateRuleManager _manager;

    public PayCodeStateRulesRecipeStep(IPayCodeStateRuleManager manager)
        : base(PayrollConstants.PayCodeStateRulesRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<PayCodeStateRule> FindExistingAsync(string id, JsonObject data)
        => await base.FindExistingAsync(id, data)
            ?? (await _manager.ListAsync()).FirstOrDefault(rule => string.Equals(rule.Jurisdiction, data[nameof(PayCodeStateRule.Jurisdiction)]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(rule.Category, data[nameof(PayCodeStateRule.Category)]?.GetValue<string>(), StringComparison.Ordinal)
                && string.Equals(rule.FormBoxes?.FirstOrDefault(), (data[nameof(PayCodeStateRule.FormBoxes)] as JsonArray)?.FirstOrDefault()?.GetValue<string>(), StringComparison.Ordinal)
                && string.Equals(rule.FirstDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), data[nameof(PayCodeStateRule.FirstDay)]?.GetValue<string>(), StringComparison.Ordinal));
}

/// <summary>
/// Describes the "PayrollPayCodeStateRules" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class PayCodeStateRulesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.PayCodeStateRulesRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.PayCodeStateRulesRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollPayCodeStateRules'.")),
                (PayCodeStateRulesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(PayCodeStateRule.ItemId), Text("The 26-character id; omit it to match by state, tax and first form box, or create one.")),
                            (nameof(PayCodeStateRule.Jurisdiction), Text("The state, such as US-PA.")),
                            (nameof(PayCodeStateRule.Category), Text("The tax category, such as IncomeTax.")),
                            (nameof(PayCodeStateRule.FormBoxes), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The form boxes the pay codes report to, such as W2:12D.")),
                            (nameof(PayCodeStateRule.Treatment), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<PayCodeTaxTreatment>()).Description("How the state counts the pay.")),
                            (nameof(PayCodeStateRule.EmployerContributions), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the rule is also for what the employer puts in.")),
                            (nameof(PayCodeStateRule.FirstDay), Text("The first day, as yyyy-MM-dd; omit it when it always applied.")),
                            (nameof(PayCodeStateRule.LastDay), Text("The last day, as yyyy-MM-dd; omit it while it applies.")),
                            (nameof(PayCodeStateRule.Source), Text("The id of the official document in the source register.")),
                            (nameof(PayCodeStateRule.SourcePage), Text("Where in the document.")))
                        .Required(nameof(PayCodeStateRule.Jurisdiction), nameof(PayCodeStateRule.Category), nameof(PayCodeStateRule.FormBoxes), nameof(PayCodeStateRule.Treatment))
                        .AdditionalProperties(true))
                    .Description("The records to create or update.")))
            .Required("name", PayCodeStateRulesRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);
}
