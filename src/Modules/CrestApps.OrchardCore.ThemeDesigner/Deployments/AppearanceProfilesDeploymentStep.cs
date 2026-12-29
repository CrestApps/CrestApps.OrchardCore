using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ThemeDesigner.Deployments;

/// <summary>
/// Exports the appearance profiles.
/// </summary>
public sealed class AppearanceProfilesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AppearanceProfilesDeploymentStep>("Design");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AppearanceProfilesDeploymentStep>("Appearance profiles");

    /// <inheritdoc />
    public static string Name => ThemeDesignerConstants.RecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets whether the site that receives the profiles also publishes the one that is published here.
    /// </summary>
    public bool PublishOnImport { get; set; }
}
