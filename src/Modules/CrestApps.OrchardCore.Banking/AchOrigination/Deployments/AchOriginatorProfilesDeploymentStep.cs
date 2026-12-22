using System.Text.Json.Serialization;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Deployments;

/// <summary>
/// Exports the ACH originators. Files and returns are records of what happened and stay on the site.
/// </summary>
public sealed class AchOriginatorProfilesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AchOriginatorProfilesDeploymentStep>("Finance");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AchOriginatorProfilesDeploymentStep>("ACH originators");

    /// <inheritdoc />
    public override string Name => AchOriginationConstants.ProfilesRecipeStepName;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}
