using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TenantHierarchy.Deployments;

/// <summary>
/// Exports the plans of child tenants as a <c>TenantHierarchyChildPlans</c> recipe step. Child tenants are written by entry id and slug.
/// </summary>
public sealed class ChildPlansDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ChildPlansDeploymentStep>("Tenants");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ChildPlansDeploymentStep>("Child tenant plans");

    /// <inheritdoc/>
    public static string Name => TenantHierarchyConstants.Recipes.ChildPlans;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
