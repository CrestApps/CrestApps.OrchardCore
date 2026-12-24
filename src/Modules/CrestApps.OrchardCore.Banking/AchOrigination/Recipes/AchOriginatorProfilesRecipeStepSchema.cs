using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Recipes;

/// <summary>
/// Describes the "AchOriginatorProfiles" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class AchOriginatorProfilesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => AchOriginationConstants.ProfilesRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(AchOriginationConstants.ProfilesRecipeStepName).Description("Recipe step discriminator. Must be 'AchOriginatorProfiles'.")),
                (AchOriginatorProfilesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The originator's 26-character id; omit it to match by name or create one.")),
                            ("Name", Text("The originator's name.")),
                            ("IsEnabled", Flag("Whether files are sent with it. One originator per bank account can be on.")),
                            ("BankAccountId", Text("The id of the business's own checking or savings account the files are sent from.")),
                            ("CompanyName", Text("The name on the payee's bank statement, 16 characters at most.")),
                            ("CompanyIdentification", Text("The company identification the bank gave, 10 characters at most.")),
                            ("CompanyEntryDescription", Text("What the entries are, such as PAYROLL, 10 characters at most.")),
                            ("CompanyDiscretionaryData", Text("Text for the business's or the bank's own use, 20 characters at most.")),
                            ("ImmediateOrigin", Text("The origin the bank gave, 10 characters at most.")),
                            ("ImmediateOriginName", Text("The origin's name, 23 characters at most.")),
                            ("ImmediateDestination", Text("The routing number of the bank that receives the file; empty for the account's own bank.")),
                            ("ImmediateDestinationName", Text("The name of the bank that receives the file, 23 characters at most.")),
                            ("OriginatingRoutingNumber", Text("The routing number of the bank that sends the entries (ODFI), when it is not the account's own bank.")),
                            ("IncludeOffset", Flag("Whether each batch ends with an entry on the account for its total.")),
                            ("AllowSameDay", Flag("Whether entries may settle the day they are sent. Off unless the bank agreed to it.")),
                            ("TransportName", Text("The way files are sent; empty by hand.")),
                            ("MaxFileCredits", Limit("The most one file may send out; empty for no limit.")),
                            ("MaxDayCredits", Limit("The most a day's files may send out; empty for no limit.")),
                            ("MaxFileDebits", Limit("The most one file may collect; empty for no limit.")),
                            ("MaxDayDebits", Limit("The most a day's files may collect; empty for no limit.")),
                            ("UnauthorizedReturnRateLimit", Rate("The unauthorized return rate that raises an alert, in percent.")),
                            ("AdministrativeReturnRateLimit", Rate("The administrative return rate that raises an alert, in percent.")),
                            ("OverallReturnRateLimit", Rate("The overall return rate that raises an alert, in percent.")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The ACH originators to create, or update by id or name. Import their bank accounts first.")))
            .Required("name", AchOriginatorProfilesRecipeStep.EntriesName)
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

    private static JsonSchemaBuilder Rate(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0).Maximum(100).Description(description);
}
