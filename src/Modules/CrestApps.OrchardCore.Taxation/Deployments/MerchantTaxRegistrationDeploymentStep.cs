using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Deployments;

/// <summary>
/// Exports the store's own tax registrations, with their jurisdictions, numbers and thresholds, as a <c>MerchantTaxRegistration</c> recipe step.
/// </summary>
public sealed class MerchantTaxRegistrationDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<MerchantTaxRegistrationDeploymentStep>("Taxation");
    private static readonly LocalizationSource _title = LocalizationSource.Create<MerchantTaxRegistrationDeploymentStep>("Tax registrations");

    /// <inheritdoc/>
    public static string Name => TaxationDeploymentSteps.MerchantTaxRegistration;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
