using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "CreateOrUpdateIndexProfile" recipe step — manages index profiles across search providers.
/// </summary>
public sealed class CreateOrUpdateIndexProfileRecipeStep : IRecipeStep
{
    private JsonSchema _cached;
    public string Name => "CreateOrUpdateIndexProfile";

    /// <summary>
    /// Retrieves the schema async.
    /// </summary>
    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= CreateSchema();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchema CreateSchema()
    {
        var profile = RecipeStepSchemaBuilders.Object(
            [
                ("Id", RecipeStepSchemaBuilders.String().Description("The identifier of the index profile. An existing profile with this identifier is updated.")),
                ("Name", RecipeStepSchemaBuilders.String().Description("The unique name of the index profile. When no profile has the identifier, an existing profile with this name is updated.")),
                ("IndexName", RecipeStepSchemaBuilders.String().Description("The name of the index in the provider. It can't be changed later.")),
                ("ProviderName", RecipeStepSchemaBuilders.String().Examples("Lucene", "Elasticsearch", "AzureAISearch").Description("The name of the index provider: 'Lucene', 'Elasticsearch' or 'AzureAISearch'. Required to create a profile.")),
                ("Type", RecipeStepSchemaBuilders.String().Examples("Content").Description("What the profile indexes, for example 'Content' for content items. Required to create a profile.")),
                ("CreatedUtc", RecipeStepSchemaBuilders.String().Description("The UTC date and time when the profile was created. Exported for information only.")),
                ("OwnerId", RecipeStepSchemaBuilders.String().Description("The identifier of the user who owns the profile. Exported for information only.")),
                ("Author", RecipeStepSchemaBuilders.String().Description("The user name of the author of the profile. Exported for information only.")),
                ("Properties", IndexProfileSchemaBuilders.Properties()),
            ]);

        // The step reads the array whatever the case of its name. Deployment plans and the Orchard Core docs write 'indexes',
        // which can't be described next to 'Indexes': schemas are read as objects whose names ignore case.
        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", RecipeStepSchemaBuilders.String().Const("CreateOrUpdateIndexProfile").Description("Recipe step discriminator. Must be 'CreateOrUpdateIndexProfile'.")),
                ("Indexes", RecipeStepSchemaBuilders.Array(profile).Description("Index profiles to create or update.")))
            .Required("name")
            .AnyOf(
                new JsonSchemaBuilder().Required("Indexes"),
                new JsonSchemaBuilder().Required("indexes"))
            .AdditionalProperties(true)
            .Build();
    }
}
