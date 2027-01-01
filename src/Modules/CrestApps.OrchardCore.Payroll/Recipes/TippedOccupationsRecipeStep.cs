using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Imports the occupations whose tips qualify, matched by id and then by code.
/// </summary>
internal sealed class TippedOccupationsRecipeStep : CatalogRecipeStep<TippedOccupation>
{
    public const string EntriesName = "Occupations";

    private readonly ITippedOccupationManager _manager;

    public TippedOccupationsRecipeStep(ITippedOccupationManager manager)
        : base(PayrollConstants.TippedOccupationsRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<TippedOccupation> FindExistingAsync(string id, JsonObject data)
        => await base.FindExistingAsync(id, data)
            ?? (await _manager.ListAsync()).FirstOrDefault(occupation => string.Equals(occupation.Code, data[nameof(TippedOccupation.Code)]?.GetValue<string>(), StringComparison.Ordinal));
}

/// <summary>
/// Describes the "PayrollTippedOccupations" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class TippedOccupationsRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.TippedOccupationsRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.TippedOccupationsRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollTippedOccupations'.")),
                (TippedOccupationsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(TippedOccupation.ItemId), Text("The 26-character id; omit it to match by code, or create one.")),
                            (nameof(TippedOccupation.Code), Text("The code: three digits, such as 102.")),
                            (nameof(TippedOccupation.Title), Text("What the occupation is called.")),
                            (nameof(TippedOccupation.Source), Text("The id of the official document in the source register.")),
                            (nameof(TippedOccupation.SourcePage), Text("Where in the document.")))
                        .Required(nameof(TippedOccupation.Code), nameof(TippedOccupation.Title))
                        .AdditionalProperties(true))
                    .Description("The records to create or update.")))
            .Required("name", TippedOccupationsRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);
}
