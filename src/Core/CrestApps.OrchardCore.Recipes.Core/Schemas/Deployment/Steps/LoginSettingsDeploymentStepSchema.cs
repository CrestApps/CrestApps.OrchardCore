namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>LoginSettings</c> object of the site settings.
/// </summary>
public sealed class LoginSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "LoginSettings";
}
