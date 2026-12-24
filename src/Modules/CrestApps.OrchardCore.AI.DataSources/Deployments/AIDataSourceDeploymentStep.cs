using CrestApps.OrchardCore.AI.DataSources.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.DataSources.Deployments;

/// <summary>
/// Represents a deployment step that exports AI data sources.
/// </summary>
public sealed class AIDataSourceDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AIDataSourceDeploymentStep>("Artificial intelligence");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AIDataSourceDeploymentStep>("AI data sources");

    /// <inheritdoc />
    public static string Name => AIDataSourceStep.StepKey;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets the include all.
    /// </summary>
    public bool IncludeAll { get; set; }

    /// <summary>
    /// Gets or sets the source ids.
    /// </summary>
    public string[] SourceIds { get; set; }
}
