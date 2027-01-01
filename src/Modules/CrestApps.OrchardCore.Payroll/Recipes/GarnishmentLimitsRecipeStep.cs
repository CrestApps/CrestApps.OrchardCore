using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Imports the limits of garnishment orders, matched by id and then by kind and first day.
/// </summary>
internal sealed class GarnishmentLimitsRecipeStep : CatalogRecipeStep<GarnishmentLimit>
{
    public const string EntriesName = "Limits";

    private readonly IGarnishmentLimitManager _manager;

    public GarnishmentLimitsRecipeStep(IGarnishmentLimitManager manager)
        : base(PayrollConstants.GarnishmentLimitsRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<GarnishmentLimit> FindExistingAsync(string id, JsonObject data)
        => await base.FindExistingAsync(id, data)
            ?? (await _manager.ListAsync()).FirstOrDefault(limit => string.Equals(limit.Type.ToString(), data[nameof(GarnishmentLimit.Type)]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(limit.FirstDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), data[nameof(GarnishmentLimit.FirstDay)]?.GetValue<string>(), StringComparison.Ordinal));
}

/// <summary>
/// Describes the "PayrollGarnishmentLimits" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class GarnishmentLimitsRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.GarnishmentLimitsRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.GarnishmentLimitsRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollGarnishmentLimits'.")),
                (GarnishmentLimitsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(GarnishmentLimit.ItemId), Text("The limit's 26-character id; omit it to match by kind and first day, or create one.")),
                            (nameof(GarnishmentLimit.Type), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<GarnishmentType>()).Description("The kind of order.")),
                            (nameof(GarnishmentLimit.FirstDay), Text("The first day, as yyyy-MM-dd; omit it when it always applied.")),
                            (nameof(GarnishmentLimit.LastDay), Text("The last day, as yyyy-MM-dd; omit it while it applies.")),
                            (nameof(GarnishmentLimit.Priority), new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The place among a person's orders: the lowest number is withheld first.")),
                            (nameof(GarnishmentLimit.LimitPercent), Number("The most the orders may take, as a percent of disposable earnings; omit it for no percent limit.")),
                            (nameof(GarnishmentLimit.LimitPercentWithDependents), Number("The percent when the person supports another spouse or child, for support orders.")),
                            (nameof(GarnishmentLimit.ArrearsPoints), Number("The points added for support more than 12 weeks overdue.")),
                            (nameof(GarnishmentLimit.ProtectedWeeklyAmount), Number("The pay a week the orders leave to the person.")),
                            (nameof(GarnishmentLimit.Source), Text("The id of the official document in the source register.")),
                            (nameof(GarnishmentLimit.SourcePage), Text("Where in the document.")))
                        .Required(nameof(GarnishmentLimit.Type), nameof(GarnishmentLimit.Priority))
                        .AdditionalProperties(true))
                    .Description("The limits to create or update.")))
            .Required("name", GarnishmentLimitsRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Number(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number).Description(description);
}
