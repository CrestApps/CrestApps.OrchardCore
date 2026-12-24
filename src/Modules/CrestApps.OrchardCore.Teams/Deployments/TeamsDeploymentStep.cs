using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Teams.Deployments;

/// <summary>
/// Exports every team, with its parent by name.
/// </summary>
public sealed class TeamsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TeamsDeploymentStep>("Organization");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TeamsDeploymentStep>("Teams");

    /// <inheritdoc />
    public static string Name => TeamsConstants.RecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
