using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Memberships.Deployments;

/// <summary>
/// Exports every membership, with its member by user name, as a <c>Memberships</c> recipe step. The member's user id and the roles the membership put them in belong to the site, so they are left out.
/// </summary>
public sealed class MembershipsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<MembershipsDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<MembershipsDeploymentStep>("Memberships");

    /// <inheritdoc/>
    public static string Name => MembershipsConstants.Recipes.Memberships;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
