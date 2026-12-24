namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>ExportContentToDeploymentTargetSettings</c> object of the site settings.
/// </summary>
public sealed class ExportContentToDeploymentTargetSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "ExportContentToDeploymentTargetSettings";
}
