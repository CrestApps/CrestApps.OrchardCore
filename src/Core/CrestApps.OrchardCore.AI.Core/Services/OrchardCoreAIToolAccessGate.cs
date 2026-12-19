using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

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
        _gate = new DefaultAIToolAccessGate(services, logger);
    }

    /// <inheritdoc/>
    public ValueTask<bool> CanOfferAsync(AIToolAccessSubject tool, AIToolCaller caller, CancellationToken cancellationToken = default)
        => _gate.CanOfferAsync(tool, Classify(caller), cancellationToken);

    /// <inheritdoc/>
    public ValueTask<AIToolAccessDecision> CanCallAsync(AIToolAccessSubject tool, AIToolCaller caller, AIFunctionArguments arguments, CancellationToken cancellationToken = default)
        => _gate.CanCallAsync(tool, Classify(caller), arguments, cancellationToken);

    /// <summary>
    /// Gets the caller the gate decides for: a key or an application that CrestApps.Core reads as a signed-in person is a
    /// service. The same caller comes back for the same principal, so the gate's answers are remembered for the request.
    /// </summary>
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
