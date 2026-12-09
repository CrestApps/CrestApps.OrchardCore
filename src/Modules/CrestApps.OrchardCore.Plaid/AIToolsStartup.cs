using CrestApps.Core.AI;
using CrestApps.OrchardCore.Plaid.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Plaid;

/// <summary>
/// Adds the Plaid AI tool when the Orchard Core AI Agent feature is on: a test of the saved Plaid settings, as the Test
/// button of Settings › Plaid does.
/// </summary>
[Feature(PlaidConstants.Features.Plaid)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<TestPlaidConnectionTool>(TestPlaidConnectionTool.TheName)
            .WithTitle(S["Test Plaid Connection"])
            .WithDescription(S["Asks Plaid for a link token with the saved settings and says whether they work."])
            .WithCategory(S["Banking"])
            .Selectable();
    }
}
