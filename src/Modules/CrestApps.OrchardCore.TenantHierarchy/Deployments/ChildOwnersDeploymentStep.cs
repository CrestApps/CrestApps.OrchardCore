using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TenantHierarchy.Deployments;

/// <summary>
/// Exports the records child tenants belong to as a <c>TenantHierarchyChildOwners</c> recipe step. Child tenants are written by entry id and slug.
/// </summary>
public sealed class ChildOwnersDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ChildOwnersDeploymentStep>("Tenants");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ChildOwnersDeploymentStep>("Child tenant owners");

    /// <inheritdoc/>
    public static string Name => TenantHierarchyConstants.Recipes.ChildOwners;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
