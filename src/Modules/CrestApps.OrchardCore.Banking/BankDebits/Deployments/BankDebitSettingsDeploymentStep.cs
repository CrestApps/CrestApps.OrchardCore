using System.Text.Json.Serialization;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Deployments;

/// <summary>
/// Exports the settings of bank debits. No debit and no bank account is exported.
/// </summary>
public sealed class BankDebitSettingsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<BankDebitSettingsDeploymentStep>("Configuration");
    private static readonly LocalizationSource _title = LocalizationSource.Create<BankDebitSettingsDeploymentStep>("Bank debit settings");

    /// <inheritdoc />
    public override string Name => nameof(BankDebitSettingsDeploymentStep);

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}
