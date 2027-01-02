using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Deployments;

/// <summary>
/// Exports every allocation, released ones included.
/// </summary>
public sealed class AllocationsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AllocationsDeploymentStep>("Resource planning");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AllocationsDeploymentStep>("Allocations");

    /// <inheritdoc/>
    public static string Name => ResourcePlanningConstants.RecipeSteps.Allocations;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
