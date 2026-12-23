namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>GoogleAnalyticsSettings</c> object of the site settings.
/// </summary>
public sealed class GoogleAnalyticsSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "GoogleAnalyticsSettings";
}
