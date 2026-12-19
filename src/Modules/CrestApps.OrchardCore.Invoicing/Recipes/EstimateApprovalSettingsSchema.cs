using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Invoicing.Recipes;

/// <summary>
/// Describes <see cref="EstimateApprovalSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class EstimateApprovalSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(EstimateApprovalSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The thresholds from which an estimate needs approval before it is sent.")
            .Properties(
                ("MinimumMarginPercent", new JsonSchemaBuilder().Type(SchemaValueType.Number, SchemaValueType.Null).Description("The lowest margin, in percent of what the estimate brings in, sent without approval; null for no margin rule.")),
                ("MaximumDiscountPercent", new JsonSchemaBuilder().Type(SchemaValueType.Number, SchemaValueType.Null).Description("The highest discount, in percent of the list price, sent without approval; null for no discount rule.")))
            .AdditionalProperties(true);
}
