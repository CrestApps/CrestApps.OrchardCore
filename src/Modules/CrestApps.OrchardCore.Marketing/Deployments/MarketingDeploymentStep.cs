using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Marketing.Deployments;

/// <summary>
/// Exports every marketing segment and campaign as a <c>MarketingSegments</c> and a <c>MarketingCampaigns</c> recipe step. Campaigns are exported without their delivery, and import as drafts.
/// </summary>
public sealed class MarketingDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<MarketingDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<MarketingDeploymentStep>("Marketing segments and campaigns");

    /// <inheritdoc/>
    public static string Name => nameof(MarketingDeploymentStep);

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
