using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "lucene-index" recipe step — creates or updates Lucene search indexes.
/// </summary>
public sealed class LuceneIndexRecipeStep : IRecipeStep
{
    private JsonSchema _cached;
    public string Name => "lucene-index";

    /// <summary>
    /// Retrieves the schema async.
    /// </summary>
    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= CreateSchema();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchema CreateSchema()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("lucene-index").Description("Recipe step discriminator. Must be 'lucene-index'.")),
                ("Indices", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .AdditionalProperties(RecipeStepSchemaBuilders.Object(
                        [
                            .. IndexProfileSchemaBuilders.ContentProperties(),
                            IndexProfileSchemaBuilders.AnalyzerName(),
                            ("StoreSourceData", RecipeStepSchemaBuilders.Boolean().Description("Whether the index stores the source of the documents.")),
                            ("Name", RecipeStepSchemaBuilders.String().Description("The name of the index profile. Defaults to the name of the index.")),
                            ("Properties", IndexProfileSchemaBuilders.Properties()),
                        ])))
                    .Description("Lucene indexes of content items to create. Each object has one property per index: its name is the name of the index and its value the settings of the index. An index that exists is kept as it is. Prefer the 'CreateOrUpdateIndexProfile' step.")))
            .Required("name", "Indices")
            .AdditionalProperties(true)
            .Build();
}
