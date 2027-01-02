using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Recipes;

/// <summary>
/// Imports how each state's local tax codes are found, matched by id and then by state and first day.
/// </summary>
internal sealed class LocalTaxCodeRulesRecipeStep : CatalogRecipeStep<LocalTaxCodeRule>
{
    public const string EntriesName = "Rules";

    private readonly ILocalTaxCodeRuleManager _manager;

    public LocalTaxCodeRulesRecipeStep(ILocalTaxCodeRuleManager manager)
        : base(LocalTaxesConstants.CodeRulesRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<LocalTaxCodeRule> FindExistingAsync(string id, JsonObject data)
        => await base.FindExistingAsync(id, data)
            ?? (await _manager.ListAsync()).FirstOrDefault(rule => string.Equals(rule.Jurisdiction, data[nameof(LocalTaxCodeRule.Jurisdiction)]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(rule.FirstDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), data[nameof(LocalTaxCodeRule.FirstDay)]?.GetValue<string>(), StringComparison.Ordinal));
}

/// <summary>
/// Describes the "PayrollLocalTaxCodeRules" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class LocalTaxCodeRulesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => LocalTaxesConstants.CodeRulesRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(LocalTaxesConstants.CodeRulesRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollLocalTaxCodeRules'.")),
                (LocalTaxCodeRulesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(LocalTaxCodeRule.ItemId), Text("The 26-character id; omit it to match by state and first day, or create one.")),
                            (nameof(LocalTaxCodeRule.Jurisdiction), Text("The state, such as US-OH.")),
                            (nameof(LocalTaxCodeRule.Home), Text("How the home gives its code.").Enum(Enum.GetNames<LocalTaxCodeSource>())),
                            (nameof(LocalTaxCodeRule.Work), Text("How the work gives its code.").Enum(Enum.GetNames<LocalTaxCodeSource>())),
                            (nameof(LocalTaxCodeRule.Nonresident), Text("How the work gives the home's code of someone who lives in another state.").Enum(Enum.GetNames<LocalTaxCodeSource>())),
                            (nameof(LocalTaxCodeRule.NonresidentCode), Text("The home's code of someone who lives in another state.")),
                            (nameof(LocalTaxCodeRule.NoMunicipalityCode), Text("The code of work outside any municipality.")),
                            (nameof(LocalTaxCodeRule.UnlistedHomeHasNoTax), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether a home whose place has no code has no tax.")),
                            (nameof(LocalTaxCodeRule.HomeOfJanuary1), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the home of January 1 counts for the whole year.")),
                            (nameof(LocalTaxCodeRule.CountiesWithoutCodes), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The FIPS codes of the counties whose own tax replaces the ones that go by a code.")),
                            (nameof(LocalTaxCodeRule.CityOfCounty), new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The cities that tax a whole county: the county's FIPS code with the city's jurisdiction.")),
                            (nameof(LocalTaxCodeRule.Places), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The state's list, a place each: code|county|municipality|school district.")),
                            (nameof(LocalTaxCodeRule.FirstDay), Text("The first day, as yyyy-MM-dd; omit it when it always applied.")),
                            (nameof(LocalTaxCodeRule.LastDay), Text("The last day, as yyyy-MM-dd; omit it while it applies.")),
                            (nameof(LocalTaxCodeRule.Source), Text("The id of the official document in the source register.")))
                        .Required(nameof(LocalTaxCodeRule.Jurisdiction))
                        .AdditionalProperties(true))
                    .Description("The records to create or update.")))
            .Required("name", LocalTaxCodeRulesRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);
}
