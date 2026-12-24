using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Core.Migrations;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Marketing.Migrations;

/// <summary>
/// Turns on what Marketing came to depend on when campaigns moved to the Email Messaging Channel (the channel, Consent,
/// Liquid and Resources), for a site that had Marketing on before.
/// </summary>
internal sealed class MarketingFeatureDependenciesMigrations : DataMigration
{
    /// <summary>
    /// The features Marketing came to depend on.
    /// </summary>
    internal static readonly string[] FeatureIds =
    [
        MessagingConstants.Feature.Email,
        ConsentConstants.Features.Consent,
        OrchardCoreFeatureIds.Liquid,
        ResourcesConstants.Feature.Area,
    ];

    private readonly ShellSettings _shellSettings;
    private readonly IShellFeaturesManager _shellFeaturesManager;

    public MarketingFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
    {
        _shellSettings = shellSettings;
        _shellFeaturesManager = shellFeaturesManager;
    }

    public async Task<int> CreateAsync()
        => await NewFeatureDependencies.EnableAsync(_shellSettings, _shellFeaturesManager, "enable-marketing-dependencies", FeatureIds) ? 1 : 0;
}
