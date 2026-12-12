using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Recipes;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Rates.Deployments;

/// <summary>
/// Exports every rate card. Put the Work Roles step before it, so a target site has the roles its lines name.
/// </summary>
public sealed class RateCardsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RateCardsDeploymentStep>("Rates");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RateCardsDeploymentStep>("Rate cards");

    /// <inheritdoc/>
    public override string Name => RatesConstants.RecipeSteps.RateCards;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every rate card into a deployment plan's recipe.
/// </summary>
internal sealed class RateCardsDeploymentSource : CatalogDeploymentSource<RateCardsDeploymentStep, RateCard>
{
    public RateCardsDeploymentSource(IRateCardManager manager)
        : base(RateCardsRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Describes the rate cards deployment step.
/// </summary>
internal sealed class RateCardsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(RateCardsDeploymentStep);

    protected override string DisplayText => "Rate cards";

    protected override string Description => "Exports every rate card.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
