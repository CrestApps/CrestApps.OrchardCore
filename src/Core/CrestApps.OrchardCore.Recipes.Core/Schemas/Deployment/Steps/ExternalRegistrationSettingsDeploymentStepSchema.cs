namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the deployment step that exports the <c>ExternalRegistrationSettings</c> object of the site settings.
/// </summary>
public sealed class ExternalRegistrationSettingsDeploymentStepSchema : SiteSettingsPropertyDeploymentStepSchemaBase
{
    /// <inheritdoc />
    protected override string SettingsName => "ExternalRegistrationSettings";
}
