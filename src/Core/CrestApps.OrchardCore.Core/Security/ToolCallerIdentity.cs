using System.Security.Claims;
using CrestApps.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Who is driving an AI tool call, for every building block's tools. The AI building blocks sign some callers in with a
/// key that stands for no one in particular (a browser key, the A2A host's key); such a caller is authenticated, but
/// holds no user's rights, and Orchard Core would otherwise give it those of the Authenticated role, so every tool would
/// treat all of them as one shared signed-in user. Tools ask here rather than test <c>Identity.IsAuthenticated</c>.
/// </summary>
public static class ToolCallerIdentity
{
    /// <summary>
    /// The claim on a caller signed in with a key that stands for no one in particular.
    /// </summary>
    public const string AnonymousKeyClaimType = "crestapps_anonymous_key";

    /// <summary>
    /// The claim on a caller signed in with a key rather than as a person, whatever rights the key has.
    /// </summary>
    public const string KeyClaimType = "crestapps_key_caller";

    /// <summary>
    /// Gets the person driving the tool call. The chat hubs publish the connection's caller through the user accessor,
    /// where HttpContext may be missing; otherwise it is the request's user.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The caller, or <see langword="null"/> when there is none.</returns>
    public static ClaimsPrincipal GetCaller(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.GetService<IUserAccessor>()?.User ?? services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
    }

    /// <summary>
    /// Gets the person a save is made for, in a handler or validator that a page, an API request and a tool call all run.
    /// It must not read the request alone: a chat run goes on for a while after its connection closes, with its caller in
    /// the user accessor and no request left, so a check that trusts work with no user would let it through.
    /// </summary>
    /// <param name="userAccessors">The registered user accessors; none when the AI building blocks are off.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <returns>The caller, or <see langword="null"/> when there is none, such as at setup or in a background task.</returns>
    public static ClaimsPrincipal GetCaller(IEnumerable<IUserAccessor> userAccessors, IHttpContextAccessor httpContextAccessor)
        => userAccessors?.LastOrDefault()?.User ?? httpContextAccessor?.HttpContext?.User;

    /// <summary>
    /// Whether the caller is signed in as someone: authenticated, and not with a key that stands for no one in particular.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <returns><see langword="true"/> when the caller is a signed-in user or a key with roles of its own.</returns>
    public static bool IsSignedIn(ClaimsPrincipal user)
        => user?.Identity?.IsAuthenticated == true && !IsAnonymousKey(user);

    /// <summary>
    /// Whether the caller is signed in with a key rather than as a person: a server key and the MCP server's key with
    /// rights of their own, or one that stands for no one (<see cref="IsAnonymousKey"/>). Every caller of the key has the
    /// same user id, so nothing kept for a person, such as a cart, is theirs.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <returns><see langword="true"/> for a caller with any key.</returns>
    public static bool IsKey(ClaimsPrincipal user)
        => user?.HasClaim(claim => claim.Type == KeyClaimType) == true || IsAnonymousKey(user);

    /// <summary>
    /// Whether the caller is signed in with a key that stands for no one in particular, and so has a visitor's rights.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <returns><see langword="true"/> for a caller with such a key.</returns>
    public static bool IsAnonymousKey(ClaimsPrincipal user)
        => user?.HasClaim(claim => claim.Type == AnonymousKeyClaimType) == true;

    /// <summary>
    /// The caller of the tool call when they are signed in as someone (<see cref="IsSignedIn"/>); otherwise
    /// <see langword="null"/>.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    public static ClaimsPrincipal GetSignedInCaller(IServiceProvider services)
        => GetCaller(services) is { } user && IsSignedIn(user) ? user : null;

    /// <summary>
    /// The principal whose rights the tool call has: the caller when they are signed in as someone, otherwise an anonymous
    /// visitor, so a tool open to visitors (a permission the Anonymous role holds) still answers a caller signed in with a
    /// key that stands for no one, but with a visitor's rights, never the Authenticated role's.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    public static ClaimsPrincipal GetRightsHolder(IServiceProvider services)
        => GetSignedInCaller(services) ?? new ClaimsPrincipal(new ClaimsIdentity());
}
