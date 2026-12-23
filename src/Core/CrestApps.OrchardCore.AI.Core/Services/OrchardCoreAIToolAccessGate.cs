using System.Security.Claims;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Orchard Core's <see cref="IAIToolAccessGate"/>. It decides offers and calls with CrestApps.Core's
/// <see cref="DefaultAIToolAccessGate"/>, which checks permissions with Orchard Core's <c>IAuthorizationService</c>
/// and resolves permission names through the registered <see cref="IAIToolPermissionResolver"/>, after it tells the
/// gate what kind of caller the request has.
/// </summary>
/// <remarks>
/// An API key, a host key and an OpenID application that signed in without a user are authenticated, so CrestApps.Core
/// would take them for a signed-in person. They are services (<see cref="AIToolCallerTrust.Service"/>): a tool for
/// signed-in users refuses them, and only the permissions they hold count. See
/// <see cref="AIToolCallerPrincipal.GetCaller(ClaimsPrincipal)"/>.
/// </remarks>
public sealed class OrchardCoreAIToolAccessGate : IAIToolAccessGate
{
    private readonly Dictionary<ClaimsPrincipal, AIToolCaller> _callers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, bool> _copies = new(StringComparer.Ordinal);
    private readonly Dictionary<ClaimsPrincipal, bool> _signIns = new(ReferenceEqualityComparer.Instance);
    private readonly IServiceProvider _services;
    private readonly DefaultAIToolAccessGate _gate;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardCoreAIToolAccessGate"/> class.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="logger">The logger.</param>
    public OrchardCoreAIToolAccessGate(
        IServiceProvider services,
        ILogger<DefaultAIToolAccessGate> logger)
    {
        _services = services;
        _gate = new DefaultAIToolAccessGate(services, logger);
    }

    /// <inheritdoc/>
    public async ValueTask<bool> CanOfferAsync(AIToolAccessSubject tool, AIToolCaller caller, CancellationToken cancellationToken = default)
    {
        var classified = Classify(caller);

        if (IsSecurityToolForService(tool, classified) || IsDestructiveToolForServiceVisitor(tool, classified))
        {
            return false;
        }

        if (await IsVersionCopyAgentAsync(tool, cancellationToken) || !await IsSignInCurrentAsync(classified, refresh: false, cancellationToken))
        {
            return false;
        }

        return await _gate.CanOfferAsync(tool, classified, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask<AIToolAccessDecision> CanCallAsync(AIToolAccessSubject tool, AIToolCaller caller, AIFunctionArguments arguments, CancellationToken cancellationToken = default)
    {
        var classified = Classify(caller);

        if (IsSecurityToolForService(tool, classified))
        {
            return AIToolAccessDecision.Refuse("Work that runs without a person, such as a post-session task, a workflow, an API key or an application, can't use tools that change security: tenants, features, roles, users or recipes.");
        }

        if (IsDestructiveToolForServiceVisitor(tool, classified))
        {
            return AIToolAccessDecision.Refuse("A visitor, or a key or a service acting as one, can't use a tool that deletes or destroys.");
        }

        if (await IsVersionCopyAgentAsync(tool, cancellationToken))
        {
            return AIToolAccessDecision.Refuse("A copy of an earlier version of an AI profile runs only where it is chosen by its ID, for a test case or a workflow task. It can't be called as an agent.");
        }

        if (!await IsSignInCurrentAsync(classified, refresh: true, cancellationToken))
        {
            return AIToolAccessDecision.Refuse("The user's account has changed since they signed in, so no tool runs. Tell the user to sign in again.");
        }

        return await _gate.CanCallAsync(tool, classified, arguments, cancellationToken);
    }

    // A chat keeps the user from when its page was opened. The offers of a turn read the account once; each call reads it
    // again, because a call may wait for an approval, or come late in a long turn or phone call.
    private async ValueTask<bool> IsSignInCurrentAsync(AIToolCaller caller, bool refresh, CancellationToken cancellationToken)
    {
        if (caller?.Trust != AIToolCallerTrust.User || _services.GetService<IAIUserSignInCheck>() is not { } check)
        {
            return true;
        }

        if (!refresh)
        {
            lock (_signIns)
            {
                if (_signIns.TryGetValue(caller.Principal, out var known))
                {
                    return known;
                }
            }
        }

        var isCurrent = await check.IsCurrentAsync(caller.Principal, cancellationToken);

        lock (_signIns)
        {
            _signIns[caller.Principal] = isCurrent;
        }

        return isCurrent;
    }

    // A copy of an earlier version of a profile runs only where it is chosen by its ID: it is never offered or called as an
    // agent, whatever its availability or its rule say, so a copy made before its rule was tightened, or edited since,
    // can't come back as a live agent. The answer is remembered for the request.
    private async ValueTask<bool> IsVersionCopyAgentAsync(AIToolAccessSubject tool, CancellationToken cancellationToken)
    {
        if (tool?.Type != AIToolAccessSubjectType.AgentProfile || string.IsNullOrEmpty(tool.SourceId))
        {
            return false;
        }

        lock (_copies)
        {
            if (_copies.TryGetValue(tool.SourceId, out var known))
            {
                return known;
            }
        }

        var profileManager = _services.GetService<IAIProfileManager>();
        var isCopy = profileManager is not null &&
            AIProfileVersionCopy.IsCopy(await profileManager.FindByIdAsync(tool.SourceId, cancellationToken));

        lock (_copies)
        {
            _copies[tool.SourceId] = isCopy;
        }

        return isCopy;
    }

    // A service (a role chosen for unattended work, an API key, a host key or an OpenID application without a user) never
    // runs a security tool, whatever permissions it holds: nobody watches the call, and a prompt or a key it answers to
    // may come from outside.
    private static bool IsSecurityToolForService(AIToolAccessSubject tool, AIToolCaller caller)
        => tool?.Kind == AIToolKind.Security &&
            (caller?.Trust == AIToolCallerTrust.Service || AIServiceIdentity.IsServicePrincipal(caller?.Principal));

    /// <summary>
    /// Gets the caller the gate decides for: a key or an application that CrestApps.Core reads as a signed-in person is a
    /// service. The same caller comes back for the same principal, so the gate's answers are remembered for the request.
    /// </summary>
    // A visitor is never offered a destructive tool, whatever the Anonymous role holds. A key or a service that acts as a
    // visitor (a browser key, a key or a host key with no role it may use, or unattended work with no role) is a service
    // to the gate, not a visitor, so the same floor is applied here: its permissions are only the Anonymous role's.
    private static bool IsDestructiveToolForServiceVisitor(AIToolAccessSubject tool, AIToolCaller caller)
        => tool?.Kind == AIToolKind.Destructive &&
            caller?.Trust == AIToolCallerTrust.Service &&
            ActsAsVisitor(caller.Principal);

    internal static bool ActsAsVisitor(ClaimsPrincipal principal)
    {
        if (principal is null ||
            !(AIServiceIdentity.IsServicePrincipal(principal) ||
                principal.HasClaim(claim => claim.Type is AIApiKeys.KeyClaimType or AIApiKeys.HostKeyClaimType)))
        {
            return false;
        }

        return AIServiceIdentityPrincipals.GetGrantingRoles(principal)
            .All(role => string.Equals(role, OrchardCoreConstants.Roles.Anonymous, StringComparison.OrdinalIgnoreCase));
    }

    private AIToolCaller Classify(AIToolCaller caller)
    {
        if (caller is null || caller.Trust != AIToolCallerTrust.User || !AIToolCallerPrincipal.IsApplication(caller.Principal))
        {
            return caller;
        }

        lock (_callers)
        {
            if (!_callers.TryGetValue(caller.Principal, out var service))
            {
                service = AIToolCallerPrincipal.GetCaller(caller.Principal);
                _callers[caller.Principal] = service;
            }

            return service;
        }
    }
}
