namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>GoogleAuthenticationSettings</c> object of the site settings.
/// </summary>
public sealed class GoogleAuthenticationSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "GoogleAuthenticationSettings";
}
