using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "azureai-index-create" recipe step — creates Azure AI Search indexes.
/// </summary>
public sealed class AzureAIIndexCreateRecipeStep : IRecipeStep
{
    private JsonSchema _cached;
    public string Name => "azureai-index-create";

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
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("azureai-index-create").Description("Recipe step discriminator. Must be 'azureai-index-create'.")),
                ("Indices", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(RecipeStepSchemaBuilders.Object(
                        [
                            ("Id", RecipeStepSchemaBuilders.String().Description("The identifier of the index profile. An existing profile with this identifier is updated.")),
                            ("Name", RecipeStepSchemaBuilders.String().Description("The unique name of the index profile.")),
                            ("IndexName", RecipeStepSchemaBuilders.String().Description("The name of the index in Azure AI Search.")),
                            ("ProviderName", RecipeStepSchemaBuilders.String().Const("AzureAISearch").Description("The name of the index provider, which can be omitted.")),
                            ("Type", RecipeStepSchemaBuilders.String().Default("Content").Description("What the profile indexes. Defaults to 'Content', the content items.")),
                            .. IndexProfileSchemaBuilders.ContentProperties(),
                            .. IndexProfileSchemaBuilders.AzureAISearchProperties(),
                            IndexProfileSchemaBuilders.QueryAnalyzerName(),
                            IndexProfileSchemaBuilders.DefaultSearchFields(),
                            ("Properties", IndexProfileSchemaBuilders.Properties()),
                        ]))
                    .Description("Azure AI Search index profiles to create or update. Prefer the 'CreateOrUpdateIndexProfile' step.")))
            .Required("name", "Indices")
            .AdditionalProperties(true)
            .Build();
}
