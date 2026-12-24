using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Markets.Deployments;

/// <summary>
/// Exports every market, with its countries, currency, exchange rate and rounding, as a <c>Markets</c> recipe step.
/// </summary>
public sealed class MarketsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<MarketsDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<MarketsDeploymentStep>("Markets");

    /// <inheritdoc/>
    public static string Name => MarketsConstants.Recipes.Markets;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
