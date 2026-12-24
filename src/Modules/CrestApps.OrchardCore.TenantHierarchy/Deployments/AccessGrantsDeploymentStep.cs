using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TenantHierarchy.Deployments;

/// <summary>
/// Exports who in the parent tenant may sign in to child tenants, and with which roles, as a <c>TenantHierarchyAccessGrants</c> recipe step. Users and roles are written by name and child tenants by entry id and slug.
/// </summary>
public sealed class AccessGrantsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AccessGrantsDeploymentStep>("Tenants");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AccessGrantsDeploymentStep>("Child tenant access");

    /// <inheritdoc/>
    public static string Name => TenantHierarchyConstants.Recipes.AccessGrants;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
