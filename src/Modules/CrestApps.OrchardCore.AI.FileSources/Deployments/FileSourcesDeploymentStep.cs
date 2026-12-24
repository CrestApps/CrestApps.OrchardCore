using CrestApps.OrchardCore.AI.FileSources.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.FileSources.Deployments;

/// <summary>
/// Exports every file source as a <c>FileSources</c> recipe step. Connection passwords, keys and other secrets are never exported.
/// </summary>
public sealed class FileSourcesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<FileSourcesDeploymentStep>("Artificial intelligence");
    private static readonly LocalizationSource _title = LocalizationSource.Create<FileSourcesDeploymentStep>("File sources");

    /// <inheritdoc/>
    public static string Name => FileSourcesStep.StepKey;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
