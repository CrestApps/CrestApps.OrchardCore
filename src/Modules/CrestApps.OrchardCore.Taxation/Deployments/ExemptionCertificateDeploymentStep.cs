using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Deployments;

/// <summary>
/// Exports customers' tax exemption certificates, with their ids so customers keep pointing at them, as an <c>ExemptionCertificate</c> recipe step.
/// </summary>
public sealed class ExemptionCertificateDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ExemptionCertificateDeploymentStep>("Taxation");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ExemptionCertificateDeploymentStep>("Exemption certificates");

    /// <inheritdoc/>
    public static string Name => TaxationDeploymentSteps.ExemptionCertificate;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
