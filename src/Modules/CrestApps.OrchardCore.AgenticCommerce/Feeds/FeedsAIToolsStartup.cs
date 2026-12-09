using CrestApps.Core.AI;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AgenticCommerce.Feeds;

/// <summary>
/// Registers the agent product feed AI tools when the Orchard Core AI Agent feature is on: <c>getAgentFeedStatus</c> and
/// <c>pushAgentFeeds</c>, with the permission of the Agent feeds settings page,
/// <see cref="AgentFeedPermissions.ManageAgentFeeds"/>.
/// </summary>
[Feature(AgenticCommerceConstants.Features.Feeds)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class FeedsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FeedsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FeedsAIToolsStartup(IStringLocalizer<FeedsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetAgentFeedStatusTool>(GetAgentFeedStatusTool.TheName)
            .WithTitle(S["Get Agent Feed Status"])
            .WithDescription(S["Returns the state of the AI agent product feed: how many products are in it, which are left out and why, the last SFTP push and the last push to each ACP feed API target with its result message. Use it to answer \"are our products reaching ChatGPT?\"."])
            .WithCategory(S["Agentic Commerce"])
            .Selectable();

        services.AddCoreAITool<PushAgentFeedsTool>(PushAgentFeedsTool.TheName)
            .WithTitle(S["Push Agent Feeds"])
            .WithDescription(S["Pushes the product feed now, over SFTP and to every enabled ACP feed API, using the saved settings, and returns each result. Use it after fixing products or settings instead of waiting for the nightly push."])
            .WithCategory(S["Agentic Commerce"])
            .AsExternal()
            .Selectable();
    }
}

/// <summary>
/// Registers <c>saveAgentFeedTarget</c> when the Agent feeds and AI Agent features are on, with the permission of the
/// Agent feeds settings page, <see cref="AgentFeedPermissions.ManageAgentFeeds"/>. A target's key is entered on that page
/// only.
/// </summary>
[Feature(AgenticCommerceConstants.Features.Feeds)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AgentFeedTargetsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentFeedTargetsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgentFeedTargetsAIToolsStartup(IStringLocalizer<AgentFeedTargetsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveAgentFeedTargetTool>(SaveAgentFeedTargetTool.TheName)
            .WithTitle(S["Save Agent Feed Target"])
            .WithDescription(S["Adds, changes or removes an ACP feed API target the AI agent product feed is pushed to: name, https address, feed id, country, currency and whether it is on, with the Agent feeds page's checks. The target's key is never taken here: it is entered on the Agent feeds settings page, and a target can be on only once it has one, so a new target is added off. getAgentFeedStatus lists the targets."])
            .WithCategory(S["Agentic Commerce"])
            .Selectable();
    }
}
