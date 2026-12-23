namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>TaxonomyContentsAdminListSettings</c> object of the site settings.
/// </summary>
public sealed class TaxonomyContentsAdminListSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "TaxonomyContentsAdminListSettings";
}
