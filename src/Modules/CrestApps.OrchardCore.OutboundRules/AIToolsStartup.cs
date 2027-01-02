using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.OutboundRules.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Registers the AI tools that explain the calling rules. They only read: no tool reviews a rule, changes a limit or sets
/// a refusal aside, because a person answers for those.
/// </summary>
[Feature(OutboundRulesConstants.FeatureId)]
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
        services.AddCoreAITool<CheckCallingRulesTool>(CheckCallingRulesTool.TheName)
            .WithTitle(S["Check calling rules"])
            .WithDescription(S["Says whether the calling rules allow a call or text to a phone number at this moment, which rules are against it, and when it is first possible. It contacts nobody."])
            .WithCategory(S["Telephony"])
            .AsRead()
            .RequirePermission(OutboundRulesPermissions.ViewOutboundDecisions)
            .Selectable();

        services.AddCoreAITool<ListOutboundDecisionsTool>(ListOutboundDecisionsTool.TheName)
            .WithTitle(S["List outbound decisions"])
            .WithDescription(S["Lists the newest decisions of the calling rules about calls and texts with the reason of each refusal, or returns one decision with every rule that was asked."])
            .WithCategory(S["Telephony"])
            .AsRead()
            .RequirePermission(OutboundRulesPermissions.ViewOutboundDecisions)
            .Selectable();
    }
}
