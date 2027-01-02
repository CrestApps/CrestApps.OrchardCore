using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Records;
using Json.Schema;

namespace CrestApps.OrchardCore.Resources.Recipes;

/// <summary>
/// Describes the "RecordLinks" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class RecordLinksRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => RecordLinkConstants.RecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(RecordLinkConstants.RecipeStepName).Description("Recipe step discriminator. Must be 'RecordLinks'.")),
                (RecordLinksRecipeStep.LinksProperty, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("itemId", Text("The link's id; a link that already exists in either direction is kept once.")),
                            ("from", new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern("^[^:]+:.+$").Description("The record the link was made on, written Kind:Id, such as Ticket:4x2... .")),
                            ("to", new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern("^[^:]+:.+$").Description("The record it links to, written Kind:Id.")),
                            ("kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("How the first record relates to the second, a kind an enabled feature registers, such as Related or Problem.")),
                            ("createdById", Text("The id of the user who made the link.")),
                            ("createdUtc", Text("When the link was made (UTC).")))
                        .Required("from", "to", "kind")
                        .AdditionalProperties(true))
                    .Description("The record links to add.")))
            .Required("name", RecordLinksRecipeStep.LinksProperty)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);
}
