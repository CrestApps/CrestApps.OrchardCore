using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Banking.Disbursements.AI;
using CrestApps.OrchardCore.Banking.Disbursements.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.Disbursements;

/// <summary>
/// Adds the AI tool that lists disbursements. It needs the Orchard Core AI Agent feature.
/// </summary>
[Feature(DisbursementsConstants.Features.Disbursements)]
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

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListDisbursementsTool>(ListDisbursementsTool.ToolName)
            .WithTitle(S["List disbursements"])
            .WithDescription(S["Lists the money the business sends out that the user may see: who is paid, how much, whether it was sent and arrived, and why it came back. It never shows a bank account."])
            .WithCategory(S["Banking"])
            .AsRead()
            .RequirePolicy<ListDisbursementsPolicy>()
            .Selectable();
    }
}
