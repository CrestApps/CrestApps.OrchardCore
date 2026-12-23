using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Deployments;

/// <summary>
/// Exports every agreement.
/// </summary>
public sealed class AgreementsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AgreementsDeploymentStep>("Agreements");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AgreementsDeploymentStep>("Agreements");

    /// <inheritdoc/>
    public static string Name => AgreementsConstants.RecipeStepName;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
