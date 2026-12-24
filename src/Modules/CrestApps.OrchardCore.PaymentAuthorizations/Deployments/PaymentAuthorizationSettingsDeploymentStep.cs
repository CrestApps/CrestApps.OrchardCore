using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Deployments;

/// <summary>
/// Exports the payment authorization texts and settings, as a <c>PaymentAuthorizationSettings</c> recipe step.
/// </summary>
public sealed class PaymentAuthorizationSettingsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<PaymentAuthorizationSettingsDeploymentStep>("Configuration");
    private static readonly LocalizationSource _title = LocalizationSource.Create<PaymentAuthorizationSettingsDeploymentStep>("Payment authorization settings");

    /// <inheritdoc/>
    public static string Name => nameof(PaymentAuthorizationSettingsDeploymentStep);

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
