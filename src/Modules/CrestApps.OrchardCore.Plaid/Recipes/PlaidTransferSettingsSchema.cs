using CrestApps.OrchardCore.Plaid.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Plaid.Recipes;

/// <summary>
/// Describes <see cref="PlaidTransferSettings"/> in the Settings recipe step.
/// </summary>
internal sealed class PlaidTransferSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name
        => nameof(PlaidTransferSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The Plaid Transfer settings.")
            .Properties(
                (nameof(PlaidTransferSettings.SameDayAch), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Description("Whether transfers go by Same Day ACH instead of standard ACH.")),
                (nameof(PlaidTransferSettings.SendToAccountsEnteredByNumber), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Description("Whether bank accounts not linked through Plaid are paid by their numbers (Plaid account migration, which Plaid enables on request).")),
                (nameof(PlaidTransferSettings.LedgerId), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String | SchemaValueType.Null)
                    .Description("The Plaid Ledger the money leaves from; empty for the default ledger.")),
                (nameof(PlaidTransferSettings.MaxDaysEarly), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Integer)
                    .Minimum(0)
                    .Maximum(10)
                    .Description("How many days before its arrival date a batch may be released at the earliest.")))
            .AdditionalProperties(true);
}
