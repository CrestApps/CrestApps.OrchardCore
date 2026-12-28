using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Agent.Profiles.Access;

/// <summary>
/// The access rule of setAIProfileCapabilities. The call replaces each list it gives, so a name it leaves out is a
/// removal: a tool someone with more access chose can't be dropped that way. A tool instance runs with its saved
/// credentials for everyone who may chat with the profile.
/// </summary>
internal sealed class SetAIProfileCapabilitiesPolicy : AIProfileCapabilityChangePolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetAIProfileCapabilitiesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="toolInstanceAccessor">The tool instances.</param>
    /// <param name="toolAccessEvaluator">Decides who may pick a tool.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    public SetAIProfileCapabilitiesPolicy(
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager,
        IAIToolInstanceAccessor toolInstanceAccessor,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IOptions<AIToolDefinitionOptions> toolDefinitions)
        : base(authorizationService, profileManager, toolInstanceAccessor, toolAccessEvaluator, toolDefinitions)
    {
    }

    /// <inheritdoc/>
    protected override async Task<(AIProfile Before, AIProfile After)> GetChangeAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var profile = context.Arguments.TryGetFirstString("profileId", out var profileId)
            ? await ProfileManager.FindByIdAsync(profileId.Trim(), cancellationToken)
            : null;

        if (profile is null ||
            !AgentToolArguments.TryReadStrings(context.Arguments, "toolNames", out var toolNames) ||
            !AgentToolArguments.TryReadStrings(context.Arguments, "toolInstanceNames", out var instanceNames) ||
            !AgentToolArguments.TryReadStrings(context.Arguments, "agentNames", out var agentNames))
        {
            return (null, null);
        }

        // The whole change is checked: an agent made always available is offered to work that runs as a role.
        bool? alwaysAvailable = context.Arguments.TryGetFirst<bool>("alwaysAvailable", out var available) ? available : null;
        bool? allowToolInvocation = context.Arguments.TryGetFirst<bool>("allowToolInvocation", out var allow) ? allow : null;

        var changed = profile.Clone();
        SetAIProfileCapabilitiesTool.Apply(changed, toolNames, instanceNames, agentNames, alwaysAvailable, allowToolInvocation);

        return (profile, changed);
    }
}
