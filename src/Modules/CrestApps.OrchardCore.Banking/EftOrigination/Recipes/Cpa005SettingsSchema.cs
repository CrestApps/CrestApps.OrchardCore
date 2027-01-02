using CrestApps.OrchardCore.Banking.EftOrigination.Core.Recipes;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Eft;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Recipes;

/// <summary>
/// Describes the settings of the Canadian format (CPA 005).
/// </summary>
internal sealed class Cpa005SettingsSchema : IEftFormatSettingsSchema
{
    public string SettingsName => nameof(Cpa005OriginatorSettings);

    public JsonSchemaBuilder Build()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                (nameof(Cpa005OriginatorSettings.OriginatorId), Text("The originator ID the bank gave, letters and digits.", Cpa005Format.OriginatorIdLength)),
                (nameof(Cpa005OriginatorSettings.DestinationDataCentre), Text("The five digits of the data centre that receives the files.", Cpa005Format.DataCentreLength)),
                (nameof(Cpa005OriginatorSettings.ShortName), Text("The name on the payee's bank statement.", Cpa005Format.ShortNameLength)),
                (nameof(Cpa005OriginatorSettings.LongName), Text("The business's full name.", Cpa005Format.LongNameLength)),
                (nameof(Cpa005OriginatorSettings.DirectClearerUserId), Text("The user ID at the bank that clears the payments; empty for the originator ID.", Cpa005Format.DirectClearerUserIdLength)),
                (nameof(Cpa005OriginatorSettings.TransactionCode), Text("The three-digit transaction code of payments whose purpose has none of its own, such as 450.", 3)),
                (nameof(Cpa005OriginatorSettings.FirstFileCreationNumber), Number("The number of the first file this site makes. The number of the last file does not move with a recipe: on another site, set the number the bank expects next.", Cpa005Format.MaxFileCreationNumber)),
                (nameof(Cpa005OriginatorSettings.FirstLine), Text("A line the bank asks for before the header; empty for none.", Cpa005Format.RecordLength)),
                (nameof(Cpa005OriginatorSettings.TestFileNumber), Text("What the bank asks for in the place of the number of a test file, such as TEST; empty when it numbers them like the others.", Cpa005Format.FileCreationNumberLength)),
                (nameof(Cpa005OriginatorSettings.MaxDaysAhead), new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(1).Maximum(Cpa005Format.MaxDaysAhead).Description("The most days ahead the bank takes a payment; empty for the standard's.")),
                (nameof(Cpa005OriginatorSettings.IsOneDirection), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the bank takes money sent and money collected only in files of their own.")))
            .Description("The settings of the Canadian format, Cpa005.")
            .AdditionalProperties(true);

    private static JsonSchemaBuilder Text(string description, int maxLength)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).MaxLength((uint)maxLength).Description(description);

    private static JsonSchemaBuilder Number(string description, int maximum)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Maximum(maximum).Description(description);
}
