using CrestApps.OrchardCore.Invoicing.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing;

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Invoicing AI tools worked before they needed it,
/// under the features they needed then: Invoicing with AI.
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
