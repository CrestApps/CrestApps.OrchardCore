using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.A2A.Services;

/// <summary>
/// Lets only someone who may manage A2A connections add an A2A connection to an AI profile, or remove one, through the
/// profiles API, the profile tools or the Profile Builder. A connection carries the credentials of an outside agent, so
/// attaching it hands the profile what that agent lets the connection do.
/// </summary>
internal sealed class A2AConnectionProfileAccessCheck : IAIProfileCapabilityAccessCheck
{
    public const string ConnectionsKey = "a2aConnections";

    private readonly IAuthorizationService _authorizationService;

    public A2AConnectionProfileAccessCheck(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    public async ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var before = context.Current?.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds;
        var after = context.Changed.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds;
        var mayManage = context.User is not null && await _authorizationService.AuthorizeAsync(context.User, A2APermissions.ManageA2AConnections);
        var refused = AIProfileCapabilityAccessContext.GetRefused(before, after, mayManage ? (before ?? []).Concat(after ?? []) : []);

        if (refused.Length > 0)
        {
            context.Errors[ConnectionsKey] = [$"These A2A connections can't be added or removed with your access: {string.Join(", ", refused)}."];
        }
    }
}
