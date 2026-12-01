using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.Checks.Recipes;

/// <summary>
/// Describes the "CheckRegister" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class CheckRegisterRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => ChecksConstants.RegisterRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(ChecksConstants.RegisterRecipeStepName).Description("Recipe step discriminator. Must be 'CheckRegister'.")),
                (CheckRegisterRecipeStep.ChecksProperty, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("itemId", Text("The check's id.")),
                            ("bankAccountId", Text("The id of the bank account the check is drawn on.")),
                            ("bankAccountName", Text("The bank account's name.")),
                            ("number", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("The check number.")),
                            ("payee", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object | SchemaValueType.Null)
                                .Properties(
                                    ("kind", Text("The party kind, such as Staff or User.")),
                                    ("id", Text("The party's id in its kind.")))
                                .AdditionalProperties(true)
                                .Description("Who was paid, when the payee is a party the site knows.")),
                            ("payeeName", Text("The payee's name.")),
                            ("payeeAddress", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).AdditionalProperties(true).Description("The payee's address as printed: addressLine1, addressLine2, city, region, postalCode, country (two-letter code) and the other address parts.")),
                            ("amount", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The amount.")),
                            ("currency", Text("The three-letter currency code.")),
                            ("checkDate", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The check date, yyyy-MM-dd.")),
                            ("memo", Text("The memo.")),
                            ("sourceKind", Text("The kind of record the check paid.")),
                            ("sourceId", Text("The id of the record the check paid.")),
                            ("status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Issued", "Printed", "Voided", "StopPayment", "Cleared", "Reissued", "Stale").Description("The status. A Queued check, still waiting for its number, is refused.")),
                            ("issuedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.DateTime).Description("When the check was issued (UTC).")),
                            ("printedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When the check was last printed (UTC).")),
                            ("closedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When the check was voided, stopped, reissued or went stale (UTC).")),
                            ("statusReason", Text("Why the check was voided, stopped or reissued.")),
                            ("clearedOn", Text("The date the bank paid it, yyyy-MM-dd.")),
                            ("clearedFrom", new JsonSchemaBuilder().AnyOf(new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Issued", "Printed", "Voided", "StopPayment", "Cleared", "Reissued", "Stale"), new JsonSchemaBuilder().Type(SchemaValueType.Null)).Description("The status the check had before it cleared; un-clearing returns it there.")),
                            ("voidedOn", Text("The date it was voided, yyyy-MM-dd.")),
                            ("reissuedById", Text("The id of the check that replaced this one.")),
                            ("reissueOfId", Text("The id of the check this one replaced.")),
                            ("numbering", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Next", "AtPrint", "Handwritten").Description("How the check got its number: the account's series, a print run on pre-printed stock, or written by hand.")),
                            ("isSpoiled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether it is a sheet that misprinted in a print run, kept voided so its number is never used again.")),
                            ("spoiledForId", Text("The id of the check a spoiled sheet was printed for.")))
                        .Required("bankAccountId", "number")
                        .AdditionalProperties(true))
                    .Description("The checks to add to the register as history. They are never printed or changed.")))
            .Required("name", CheckRegisterRecipeStep.ChecksProperty)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);
}
