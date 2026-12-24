using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deployments;

/// <summary>
/// Exports the email suppression list as an <c>EmailSuppressions</c> recipe step, so another site stops sending to the
/// same addresses. The addresses are personal data.
/// </summary>
public sealed class EmailSuppressionsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<EmailSuppressionsDeploymentStep>("Omnichannel");
    private static readonly LocalizationSource _title = LocalizationSource.Create<EmailSuppressionsDeploymentStep>("Email suppression list");

    /// <inheritdoc/>
    public static string Name => EmailSuppressionsStep.StepKey;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
