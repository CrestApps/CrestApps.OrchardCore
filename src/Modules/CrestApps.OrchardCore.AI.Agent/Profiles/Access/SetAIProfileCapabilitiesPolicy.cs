using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Profiles.Access;

/// <summary>
/// Checks the permission to manage AI profiles, and that the caller may pick every tool, tool instance and agent the call
/// adds or removes, as the profile editor and the AI profiles API do (<see cref="AIProfileCapabilityAccess"/>). The call
/// replaces each list it gives, so a name it leaves out is a removal: a tool someone with more access chose can't be
/// dropped that way. A tool instance runs with its saved credentials for everyone who may chat with the profile.
/// </summary>
internal sealed class SetAIProfileCapabilitiesPolicy : AIToolPermissionPolicy
{
    private readonly IAIProfileManager _profileManager;
    private readonly IAIToolInstanceAccessor _toolInstanceAccessor;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly AIToolDefinitionOptions _toolDefinitions;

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
        : base(authorizationService)
    {
        _profileManager = profileManager;
        _toolInstanceAccessor = toolInstanceAccessor;
        _toolAccessEvaluator = toolAccessEvaluator;
        _toolDefinitions = toolDefinitions.Value;
    }

    /// <inheritdoc/>
    public override Permission Permission => AIPermissions.ManageAIProfiles;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var profile = context.Arguments.TryGetFirstString("profileId", out var profileId)
            ? await _profileManager.FindByIdAsync(profileId.Trim(), cancellationToken)
            : null;

        // The tool refuses a profile that does not exist, and lists that are not lists of names.
        if (profile is null ||
            !AgentToolArguments.TryReadStrings(context.Arguments, "toolNames", out var toolNames) ||
            !AgentToolArguments.TryReadStrings(context.Arguments, "toolInstanceNames", out var instanceNames) ||
            !AgentToolArguments.TryReadStrings(context.Arguments, "agentNames", out var agentNames))
        {
            return AIToolAccessDecision.Allow();
        }

        var changed = profile.Clone();
        SetAIProfileCapabilitiesTool.Apply(changed, toolNames, instanceNames, agentNames, alwaysAvailable: null, allowToolInvocation: null);

        var refusal = AIProfileCapabilityAccess.ToRefusal(await AIProfileCapabilityAccess.CheckAsync(
            profile,
            changed,
            context.User,
            _toolAccessEvaluator,
            _toolInstanceAccessor,
            _toolDefinitions,
            _profileManager,
            AuthorizationService,
            cancellationToken));

        return refusal is null
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse(refusal);
    }
}
