using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Profiles.Access;

/// <summary>
/// Checks the permission to manage AI profiles, and that the caller may pick every tool and tool instance the call
/// adds, as the profile editor does. A tool instance runs with its saved credentials for everyone who may chat with the
/// profile.
/// </summary>
internal sealed class SetAIProfileCapabilitiesPolicy : AIToolPermissionPolicy
{
    private readonly IAIProfileManager _profileManager;
    private readonly INamedCatalog<AIToolInstance> _toolInstances;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetAIProfileCapabilitiesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="toolInstances">The tool instances.</param>
    /// <param name="toolAccessEvaluator">Decides who may pick a tool.</param>
    public SetAIProfileCapabilitiesPolicy(
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager,
        INamedCatalog<AIToolInstance> toolInstances,
        IAIToolAccessEvaluator toolAccessEvaluator)
        : base(authorizationService)
    {
        _profileManager = profileManager;
        _toolInstances = toolInstances;
        _toolAccessEvaluator = toolAccessEvaluator;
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

        // The tool refuses a profile that does not exist.
        if (profile is null)
        {
            return AIToolAccessDecision.Allow();
        }

        var current = AIProfileCapabilities.Read(profile);

        foreach (var name in GetAdded(context, "toolNames", current.ToolNames))
        {
            if (!await _toolAccessEvaluator.IsAuthorizedAsync(context.User, name))
            {
                return AIToolAccessDecision.Refuse($"Nothing was changed: the current user may not add the tool '{name}' to a profile.");
            }
        }

        foreach (var name in GetAdded(context, "toolInstanceNames", current.ToolInstanceNames))
        {
            if (await _toolInstances.FindByNameAsync(name, cancellationToken) is { } instance &&
                !await _toolAccessEvaluator.IsAuthorizedAsync(context.User, instance.GetFunctionName()))
            {
                return AIToolAccessDecision.Refuse($"Nothing was changed: the current user may not add the tool instance '{name}' to a profile.");
            }
        }

        return AIToolAccessDecision.Allow();
    }

    private static IEnumerable<string> GetAdded(AIToolAccessContext context, string argument, HashSet<string> current)
    {
        return AgentToolArguments.TryReadStrings(context.Arguments, argument, out var names) && names is not null
            ? names.Where(name => !current.Contains(name))
            : [];
    }
}
