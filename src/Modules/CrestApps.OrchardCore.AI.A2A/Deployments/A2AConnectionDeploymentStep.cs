using CrestApps.OrchardCore.AI.A2A.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.A2A.Deployments;

/// <summary>
/// Represents a deployment step that exports the A2A connections, without their credentials.
/// </summary>
public sealed class A2AConnectionDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<A2AConnectionDeploymentStep>("Artificial intelligence");
    private static readonly LocalizationSource _title = LocalizationSource.Create<A2AConnectionDeploymentStep>("A2A connections");

    /// <inheritdoc />
    public static string Name => A2AConnectionStep.StepKey;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
