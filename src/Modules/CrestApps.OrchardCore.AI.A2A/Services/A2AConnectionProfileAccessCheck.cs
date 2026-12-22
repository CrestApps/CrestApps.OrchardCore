using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;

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
    private readonly ICatalog<A2AConnection> _connections;

    internal readonly IStringLocalizer S;

    public A2AConnectionProfileAccessCheck(
        IAuthorizationService authorizationService,
        ICatalog<A2AConnection> connections,
        IStringLocalizer<A2AConnectionProfileAccessCheck> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _connections = connections;
        S = stringLocalizer;
    }

    /// <summary>
    /// Whether a user may add or remove these connections, and so see which ones exist.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may manage them.</returns>
    public async Task<bool> MayManageAsync(ClaimsPrincipal user)
        => user is not null && await _authorizationService.AuthorizeAsync(user, A2APermissions.ManageA2AConnections);

    public async ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var before = context.Current?.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds;
        var after = context.Changed.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds;
        var mayManage = await MayManageAsync(context.User);
        var refused = AIProfileCapabilityAccessContext.GetRefused(before, after, mayManage ? (before ?? []).Concat(after ?? []) : []);

        if (refused.Length > 0)
        {
            // A connection already on the profile is named by its title, with the ID an API caller sends; any other ID
            // is echoed as sent, so a caller who may not manage connections learns nothing of one they guessed.
            var onProfile = new HashSet<string>(before ?? [], StringComparer.OrdinalIgnoreCase);
            var titles = (await _connections.GetAsync(refused.Where(onProfile.Contains), cancellationToken) ?? [])
                .Where(connection => connection is not null)
                .ToDictionary(connection => connection.ItemId, connection => connection.DisplayText, StringComparer.OrdinalIgnoreCase);
            var names = refused.Select(id => AIProfileCapabilityAccessContext.Describe(id, titles.GetValueOrDefault(id)));

            context.Errors[ConnectionsKey] = [S["These A2A connections can't be added or removed with your access: {0}.", string.Join(", ", names)].Value];
        }
    }
}
