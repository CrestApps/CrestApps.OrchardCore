namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>ReCaptchaSettings</c> object of the site settings.
/// </summary>
public sealed class ReCaptchaSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "ReCaptchaSettings";
}
