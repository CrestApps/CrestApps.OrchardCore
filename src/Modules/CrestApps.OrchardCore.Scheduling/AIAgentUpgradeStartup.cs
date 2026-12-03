using CrestApps.OrchardCore.Scheduling.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Scheduling AI tools worked before they needed it,
/// under the features they needed then: the Scheduling feature with AI.
/// </summary>
[Feature(SchedulingConstants.Features.Scheduling)]
[RequireFeatures(AIFeatureIds.Area)]
public sealed class AIAgentUpgradeStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<AIAgentFeatureMigrations>();
    }
}
