using CrestApps.OrchardCore.Eft;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Recipes;

/// <summary>
/// Describes the "EftOriginatorProfiles" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class EftOriginatorProfilesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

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
                            ("OriginatorId", Text("The originator ID the bank gave, 10 letters and digits at most.")),
                            ("DestinationDataCentre", Text("The five digits of the data centre that receives the files.")),
                            ("ShortName", Text("The name on the payee's bank statement, 15 characters at most.")),
                            ("LongName", Text("The business's full name, 30 characters at most.")),
                            ("DirectClearerUserId", Text("The user ID at the bank that clears the payments, 10 characters at most; empty when the bank gave none.")),
                            ("TransactionCode", Text("The three-digit transaction code of payments that are not pay, such as 450. Pay is always 200.")),
                            ("FirstFileCreationNumber", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Maximum(EftFormat.MaxFileCreationNumber).Description("The number of the first file, for a business that sent files from another system before.")),
                            ("MaxFileCredits", Limit("The most one file may send; empty for no limit.")))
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
