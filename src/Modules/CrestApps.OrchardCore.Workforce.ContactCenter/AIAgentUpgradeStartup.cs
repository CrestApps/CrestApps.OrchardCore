using CrestApps.OrchardCore.Workforce.ContactCenter.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.ContactCenter;

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Workforce contact center AI tools worked before they
/// needed it, under the features they needed then: the forecasting feature with AI.
/// </summary>
[Feature(WorkforceContactCenterConstants.Features.Forecasting)]
[RequireFeatures(AIFeatureIds.Area)]
public sealed class ForecastingAIAgentUpgradeStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<ForecastingAIAgentFeatureMigrations>();
    }
}

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Workforce contact center AI tools worked before they
/// needed it, under the features they needed then: the adherence feature with AI.
/// </summary>
[Feature(WorkforceContactCenterConstants.Features.Adherence)]
[RequireFeatures(AIFeatureIds.Area)]
public sealed class AdherenceAIAgentUpgradeStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<AdherenceAIAgentFeatureMigrations>();
    }
}
