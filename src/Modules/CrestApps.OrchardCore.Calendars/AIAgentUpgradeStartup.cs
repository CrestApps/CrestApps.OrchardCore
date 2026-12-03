using CrestApps.OrchardCore.Calendars.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars;

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Calendars AI tools worked before they needed it,
/// under the features they needed then: the Calendars feature with AI.
/// </summary>
[Feature(CalendarsConstants.Features.Calendars)]
[RequireFeatures(AIFeatureIds.Area)]
public sealed class AIAgentUpgradeStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<AIAgentFeatureMigrations>();
    }
}
