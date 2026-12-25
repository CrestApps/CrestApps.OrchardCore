using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.SiteResources.Deployments;

/// <summary>
/// Exports the site's stylesheets and scripts.
/// </summary>
public sealed class SiteResourcesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<SiteResourcesDeploymentStep>("Design");
    private static readonly LocalizationSource _title = LocalizationSource.Create<SiteResourcesDeploymentStep>("Site resources");

    /// <inheritdoc />
    public static string Name => SiteResourcesConstants.RecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
