using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Exports every change order.
/// </summary>
public sealed class ChangeOrdersDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ChangeOrdersDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ChangeOrdersDeploymentStep>("Change orders");

    /// <inheritdoc/>
    public static string Name => ProjectsConstants.RecipeSteps.ChangeOrders;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
