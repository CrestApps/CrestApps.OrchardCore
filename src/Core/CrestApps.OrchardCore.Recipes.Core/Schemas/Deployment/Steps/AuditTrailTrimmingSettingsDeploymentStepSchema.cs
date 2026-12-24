namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>AuditTrailTrimmingSettings</c> object of the site settings.
/// </summary>
public sealed class AuditTrailTrimmingSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "AuditTrailTrimmingSettings";
}
