using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "ElasticIndexSettings" recipe step — creates or updates Elasticsearch indexes.
/// </summary>
public sealed class ElasticIndexSettingsRecipeStep : IRecipeStep
{
    private JsonSchema _cached;
    public string Name => "ElasticIndexSettings";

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
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("ElasticIndexSettings").Description("Recipe step discriminator. Must be 'ElasticIndexSettings'.")),
                ("Indices", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .AdditionalProperties(RecipeStepSchemaBuilders.Object(
                        [
                            .. IndexProfileSchemaBuilders.ContentProperties(),
                            IndexProfileSchemaBuilders.AnalyzerName(),
                            ("StoreSourceData", RecipeStepSchemaBuilders.Boolean().Description("Whether the index stores the source of the documents.")),
                            IndexProfileSchemaBuilders.QueryAnalyzerName(),
                            IndexProfileSchemaBuilders.DefaultSearchFields(),
                            ("Name", RecipeStepSchemaBuilders.String().Description("The name of the index profile. Defaults to the name of the index.")),
                            ("Properties", IndexProfileSchemaBuilders.Properties()),
                        ])))
                    .Description("Elasticsearch indexes of content items to create. Each object has one property per index: its name is the name of the index and its value the settings of the index. An index that exists is kept as it is. Prefer the 'CreateOrUpdateIndexProfile' step.")))
            .Required("name", "Indices")
            .AdditionalProperties(true)
            .Build();
}
