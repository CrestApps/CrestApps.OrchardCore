using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Checks a sign-in against the stored user.
/// </summary>
public sealed class AIUserSignInCheck : IAIUserSignInCheck
{
    private readonly IStore _store;
    private readonly ClaimsIdentityOptions _claims;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIUserSignInCheck"/> class.
    /// </summary>
    /// <param name="store">The store the users are in.</param>
    /// <param name="options">The identity options, which name the claims.</param>
    public AIUserSignInCheck(
        IStore store,
        IOptions<IdentityOptions> options)
    {
        _store = store;
        _claims = options.Value.ClaimsIdentity;
    }

    /// <inheritdoc/>
    public async ValueTask<bool> IsCurrentAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        // Only Orchard Core's own sign-in carries a security stamp. A token ends by itself, and a key is checked on each request.
        var identity = principal?.Identities.FirstOrDefault(identity =>
            identity.IsAuthenticated && identity.AuthenticationType == IdentityConstants.ApplicationScheme);

        if (identity is null)
        {
            return true;
        }

        var userId = identity.FindFirst(_claims.UserIdClaimType)?.Value;

        if (string.IsNullOrEmpty(userId))
        {
            return false;
        }

        // A session of its own: the request's session returns the user it already loaded, as they were before the change.
        await using var session = _store.CreateSession();

        var user = await session.Query<User, UserIndex>(index => index.UserId == userId).FirstOrDefaultAsync(cancellationToken);

        if (user is not { IsEnabled: true })
        {
            return false;
        }

        var stamp = identity.FindFirst(_claims.SecurityStampClaimType)?.Value;

        return stamp is null || string.Equals(stamp, user.SecurityStamp, StringComparison.Ordinal);
    }
}
