using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Deployments;

/// <summary>
/// Exports the settings of bank debits. No debit and no bank account is exported.
/// </summary>
public sealed class BankDebitSettingsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<BankDebitSettingsDeploymentStep>("Configuration");
    private static readonly LocalizationSource _title = LocalizationSource.Create<BankDebitSettingsDeploymentStep>("Bank debit settings");

    /// <inheritdoc />
    public static string Name => nameof(BankDebitSettingsDeploymentStep);

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
