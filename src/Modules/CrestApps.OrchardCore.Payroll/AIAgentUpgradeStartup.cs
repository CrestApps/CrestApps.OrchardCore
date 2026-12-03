using CrestApps.OrchardCore.Payroll.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Payroll AI tools worked before they needed it, under
/// the features they needed then: the Payroll AI feature, which needs AI.
/// </summary>
[Feature(PayrollConstants.Features.AI)]
[RequireFeatures(AIFeatureIds.Area)]
public sealed class AIAgentUpgradeStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<AIAgentFeatureMigrations>();
    }
}
