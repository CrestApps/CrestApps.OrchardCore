using CrestApps.OrchardCore.Fundraising.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Fundraising.Recipes;

/// <summary>
/// Describes <see cref="FundraisingCampaignPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class FundraisingCampaignPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(FundraisingCampaignPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a product a fundraising campaign: donors give the amount they choose toward a goal, until an end date.",
            (nameof(FundraisingCampaignPart.Goal), DecimalNumber("What the campaign raises toward, in the product's currency, or zero for no goal.")),
            (nameof(FundraisingCampaignPart.EndsUtc), UtcDateTime("When it stops taking donations, or null for no end.", optional: true)),
            (nameof(FundraisingCampaignPart.SuggestedAmounts), ListOf(RecipeStepSchemaBuilders.Number(), "The amounts offered as buttons, in the product's currency.")),
            (nameof(FundraisingCampaignPart.MinimumAmount), DecimalNumber("The least a donor can give, in the product's currency.")),
            (nameof(FundraisingCampaignPart.TaxDeductible), Flag("Whether donations get a tax receipt.")));
}
