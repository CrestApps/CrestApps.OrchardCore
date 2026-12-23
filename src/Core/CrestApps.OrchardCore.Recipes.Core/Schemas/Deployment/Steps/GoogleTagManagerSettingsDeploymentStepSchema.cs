namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>GoogleTagManagerSettings</c> object of the site settings.
/// </summary>
public sealed class GoogleTagManagerSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "GoogleTagManagerSettings";
}
