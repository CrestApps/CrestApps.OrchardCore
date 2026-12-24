using CrestApps.OrchardCore.AI.WebCrawlers.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.WebCrawlers.Deployments;

/// <summary>
/// Exports every web crawler as a <c>WebCrawlers</c> recipe step. Secrets in a crawler's settings are never exported.
/// </summary>
public sealed class WebCrawlersDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<WebCrawlersDeploymentStep>("Artificial intelligence");
    private static readonly LocalizationSource _title = LocalizationSource.Create<WebCrawlersDeploymentStep>("Web crawlers");

    /// <inheritdoc/>
    public static string Name => WebCrawlersStep.StepKey;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
