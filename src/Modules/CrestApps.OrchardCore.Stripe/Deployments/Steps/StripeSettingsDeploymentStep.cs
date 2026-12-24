using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Stripe.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports the Stripe settings, without any of the secrets they hold.
/// </summary>
public sealed class StripeSettingsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<StripeSettingsDeploymentStep>("Payments");
    private static readonly LocalizationSource _title = LocalizationSource.Create<StripeSettingsDeploymentStep>("Stripe settings");

    /// <inheritdoc />
    public static string Name => StripeDeploymentSteps.Settings;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
