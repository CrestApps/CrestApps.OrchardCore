using CrestApps.OrchardCore.Surveys.AI.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI;

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Surveys AI AI tools worked before they needed it,
/// under the features they needed then: Surveys AI, which needs AI.
/// </summary>
[RequireFeatures(AIFeatureIds.Area)]
public sealed class AIAgentUpgradeStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<AIAgentFeatureMigrations>();
    }
}
