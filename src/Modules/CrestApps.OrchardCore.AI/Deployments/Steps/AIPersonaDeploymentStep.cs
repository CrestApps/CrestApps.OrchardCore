using CrestApps.OrchardCore.AI.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Deployments.Steps;

/// <summary>
/// Exports AI personas.
/// </summary>
public sealed class AIPersonaDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AIPersonaDeploymentStep>("Artificial intelligence");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AIPersonaDeploymentStep>("AI personas");

    /// <inheritdoc />
    public static string Name => AIPersonaStep.StepKey;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets a value indicating whether every saved persona is exported.
    /// </summary>
    public bool IncludeAll { get; set; }

    /// <summary>
    /// Gets or sets the item ids of the personas to export when <see cref="IncludeAll"/> is <see langword="false"/>.
    /// </summary>
    public string[] PersonaIds { get; set; }
}
