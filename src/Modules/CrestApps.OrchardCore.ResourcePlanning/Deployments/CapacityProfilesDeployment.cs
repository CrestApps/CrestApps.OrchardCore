using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Deployments;

/// <summary>
/// Exports every capacity profile.
/// </summary>
public sealed class CapacityProfilesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<CapacityProfilesDeploymentStep>("Resource Planning");
    private static readonly LocalizationSource _title = LocalizationSource.Create<CapacityProfilesDeploymentStep>("Capacity profiles");

    /// <inheritdoc/>
    public override string Name => ResourcePlanningConstants.RecipeSteps.CapacityProfiles;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every capacity profile into a deployment plan's recipe.
/// </summary>
internal sealed class CapacityProfilesDeploymentSource : CatalogDeploymentSource<CapacityProfilesDeploymentStep, CapacityProfile>
{
    public CapacityProfilesDeploymentSource(ICatalogManager<CapacityProfile> manager)
        : base(CapacityProfilesRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<CapacityProfile> Order(IEnumerable<CapacityProfile> entries)
        => entries.OrderBy(profile => profile.StaffMemberId, StringComparer.Ordinal);
}

/// <summary>
/// Describes the capacity profiles deployment step.
/// </summary>
internal sealed class CapacityProfilesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(CapacityProfilesDeploymentStep);

    protected override string DisplayText => "Capacity profiles";

    protected override string Description => "Exports every capacity profile: each person's contract or shift pattern, holidays and utilization target.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
