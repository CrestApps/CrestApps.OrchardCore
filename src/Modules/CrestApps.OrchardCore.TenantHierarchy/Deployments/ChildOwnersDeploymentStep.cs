using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TenantHierarchy.Deployments;

/// <summary>
/// Exports the records child tenants belong to as a <c>TenantHierarchyChildOwners</c> recipe step. Child tenants are written by entry id and slug.
/// </summary>
public sealed class ChildOwnersDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ChildOwnersDeploymentStep>("Tenants");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ChildOwnersDeploymentStep>("Child tenant owners");

    /// <inheritdoc/>
    public override string Name => TenantHierarchyConstants.Recipes.ChildOwners;

    /// <inheritdoc/>
    [System.Text.Json.Serialization.JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [System.Text.Json.Serialization.JsonIgnore]
    public override LocalizationSource Title => _title;
}
