using System.Text.Json.Serialization;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Deployments;

/// <summary>
/// Exports the payment authorization texts and settings, as a <c>PaymentAuthorizationSettings</c> recipe step.
/// </summary>
public sealed class PaymentAuthorizationSettingsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<PaymentAuthorizationSettingsDeploymentStep>("Configuration");
    private static readonly LocalizationSource _title = LocalizationSource.Create<PaymentAuthorizationSettingsDeploymentStep>("Payment authorization settings");

    /// <inheritdoc/>
    public override string Name => nameof(PaymentAuthorizationSettingsDeploymentStep);

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}
