namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>AuditTrailUserEventSettings</c> object of the site settings.
/// </summary>
public sealed class AuditTrailUserEventSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "AuditTrailUserEventSettings";
}
