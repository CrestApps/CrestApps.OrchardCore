namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>ResetPasswordSettings</c> object of the site settings.
/// </summary>
public sealed class ResetPasswordSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "ResetPasswordSettings";
}
