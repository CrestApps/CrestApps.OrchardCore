using CrestApps.OrchardCore.Tickets.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Tickets AI tools worked before they needed it, under
/// the features they needed then: Tickets with AI.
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
