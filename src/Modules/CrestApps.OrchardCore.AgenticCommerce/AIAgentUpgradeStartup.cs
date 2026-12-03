using CrestApps.OrchardCore.AgenticCommerce.Migrations;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AgenticCommerce;

/// <summary>
/// Runs the upgrade that turns on Orchard Core AI Agent where the Agentic Commerce AI tools worked before they needed
/// it, under the features they needed then: the Agentic Commerce feature with AI and the product listing and feeds.
/// </summary>
[Feature(AgenticCommerceConstants.Features.AgenticCommerce)]
[RequireFeatures(AIFeatureIds.Area, ProductConstants.Feature.Listing, ProductConstants.Feature.Feeds)]
public sealed class AIAgentUpgradeStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<AIAgentFeatureMigrations>();
    }
}
