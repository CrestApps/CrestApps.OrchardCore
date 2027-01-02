using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Deployments;

/// <summary>
/// Exports every capacity profile.
/// </summary>
public sealed class CapacityProfilesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<CapacityProfilesDeploymentStep>("Resource planning");
    private static readonly LocalizationSource _title = LocalizationSource.Create<CapacityProfilesDeploymentStep>("Capacity profiles");

    /// <inheritdoc/>
    public static string Name => ResourcePlanningConstants.RecipeSteps.CapacityProfiles;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
