using CrestApps.OrchardCore.Banking.EftOrigination.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Recipes;

/// <summary>
/// Describes the "EftOriginatorProfiles" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class EftOriginatorProfilesRecipeStepSchema : IRecipeStep
{
    private readonly IEnumerable<IEftFormatSettingsSchema> _settings;

    private JsonSchema _cached;

    public EftOriginatorProfilesRecipeStepSchema(IEnumerable<IEftFormatSettingsSchema> settings)
    {
        _settings = settings;
    }

    public string Name => EftOriginationConstants.ProfilesRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(EftOriginationConstants.ProfilesRecipeStepName).Description("Recipe step discriminator. Must be 'EftOriginatorProfiles'.")),
                (EftOriginatorProfilesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The originator's 26-character id; omit it to match by name or create one.")),
                            ("Name", Text("The originator's name.")),
                            ("IsEnabled", Flag("Whether files are sent with it. One originator per bank account can be on.")),
                            ("BankAccountId", Text("The id of the business's own checking or savings account the files are sent from.")),
                            ("Format", Text("The name of the file format, such as 'Cpa005'; empty to use the only one that reaches the account.")),
                            ("MaxFileCredits", Limit("The most one file may send; empty for no limit.")),
                            ("Properties", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object)
                                .Properties([.. _settings.Select(settings => (settings.SettingsName, settings.Build()))])
                                .Description("The settings of the originator's format, by the name of their type.")
                                .AdditionalProperties(true)))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The EFT originators to create, or update by id or name. Import their bank accounts first.")))
            .Required("name", EftOriginatorProfilesRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

    private static JsonSchemaBuilder Flag(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description(description);

    private static JsonSchemaBuilder Limit(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description(description);
}
