using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Access;

/// <summary>
/// Reads who is calling an AI tool, in Orchard Core terms. Whether the caller may call it is decided before the tool runs,
/// by the rule the tool declares and CrestApps.Core's <see cref="IAIToolAccessGate"/>; a tool reads the caller to act in
/// their name, to find their own records, or to leave out the records they may not see.
/// </summary>
/// <remarks>
/// <see cref="GetCaller(ClaimsPrincipal)"/> is how Orchard Core tells the gate what kind of caller a principal is: an API
/// key, a host key or an OpenID application that signed in without a user is a service (<see cref="AIToolCallerTrust.Service"/>),
/// not a signed-in person, so a tool for signed-in users refuses it and only the permissions it holds count.
/// </remarks>
public static class AIToolCallerPrincipal
{
    // The claim of an API key a site issued for its AI APIs.
    private const string ApiKeyClaimType = "crestapps_api_key";

    // The claim of the key an MCP server or an A2A host is configured with.
    private const string HostKeyClaimType = "crestapps_host_api_key";

    // Orchard Core's OpenID Connect server marks the token of an application, as opposed to a user, with this claim.
    private const string OpenIdEntityTypeClaimType = "oc:entyp";

    private const string OpenIdApplicationEntityType = "application";

    private const string ClientIdClaimType = "client_id";

    private const string AuthorizedPartyClaimType = "azp";

    private const string SubjectClaimType = "sub";

    // Microsoft Entra ID marks an app-only token with idtyp=app (the optional claim, or its mapped type).
    private const string IdentityTypeClaimType = "idtyp";

    private const string MappedIdentityTypeClaimType = "http://schemas.microsoft.com/identity/claims/identitytype";

    private const string AppIdentityType = "app";

    // Auth0 issues a client credentials token with gty=client-credentials and the subject "<client_id>@clients".
    private const string GrantTypeClaimType = "gty";

    private const string ClientCredentialsGrantType = "client-credentials";

    private const string ClientSubjectSuffix = "@clients";

    /// <summary>
    /// Gets the caller, signed in or not. The caller <see cref="IUserAccessor"/> holds is always trusted, also a visitor who
    /// is not signed in: a phone or SMS channel publishes the customer as a visitor on purpose, even when a staff member's
    /// request starts the turn, so the request's user must not take the customer's place. The request's user counts only
    /// when no accessor is registered or the accessor holds nobody, as CrestApps.Core's own accessor does on an ordinary
    /// request.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns>
    /// The caller: a principal that is not authenticated for a visitor, or <see langword="null"/> when nobody makes the call.
    /// </returns>
    public static ClaimsPrincipal Get(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var accessor = services.GetService<IUserAccessor>();

        return accessor?.User ?? services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
    }

    /// <summary>
    /// Gets the caller when they are authenticated: a signed-in user, or a service such as an API key, an OpenID
    /// application or an AI service identity. Use <see cref="IsSignedInUser(IServiceProvider)"/> where only a person counts.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns>The caller, or <see langword="null"/> for a visitor and for a call nobody makes.</returns>
    public static ClaimsPrincipal GetSignedIn(IServiceProvider services)
    {
        return Get(services) is { Identity.IsAuthenticated: true } user
            ? user
            : null;
    }

    /// <summary>
    /// Gets the caller of the tool call as CrestApps.Core's access gate sees it.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns>The caller; a visitor when nobody is signed in.</returns>
    public static AIToolCaller GetCaller(IServiceProvider services)
        => GetCaller(Get(services));

    /// <summary>
    /// Determines whether the caller of the tool call is a person who signed in: not a visitor, an API key, an OpenID
    /// application or an AI service identity.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns><see langword="true"/> for a signed-in person.</returns>
    public static bool IsSignedInUser(IServiceProvider services)
        => GetCaller(services).Trust == AIToolCallerTrust.User;

    /// <summary>
    /// Gets the caller a principal is: a visitor when it is not authenticated, a service when it is an AI service
    /// identity, an API key, a host key or an OpenID application without a user, otherwise a signed-in person.
    /// </summary>
    /// <param name="principal">The principal, or <see langword="null"/> for a visitor.</param>
    /// <returns>The caller.</returns>
    public static AIToolCaller GetCaller(ClaimsPrincipal principal)
    {
        var caller = AIToolCaller.FromPrincipal(principal);

        if (caller.Trust != AIToolCallerTrust.User || !IsApplication(principal))
        {
            return caller;
        }

        // A key or an application is let in, but it is nobody: it is a service, whatever its own identity says.
        return AIToolCaller.FromPrincipal(AIServiceIdentity.EnsureServicePrincipal(principal, principal.Identity?.Name));
    }

    /// <summary>
    /// Determines whether a principal is an API key, a host key or an OpenID application that signed in without a user.
    /// An OpenID token is an application's when Orchard Core marks it so (<c>oc:entyp</c>), or, from another
    /// authorization server:
    /// <list type="bullet">
    /// <item><description>its subject is its client ID (the client credentials grant, RFC 9068 section 2.2; Okta, Keycloak
    /// with that mapping, Orchard Core);</description></item>
    /// <item><description>Microsoft Entra ID marks it as an app's token (<c>idtyp=app</c>, an optional claim the app
    /// registration must turn on);</description></item>
    /// <item><description>Auth0 marks its grant as client credentials (<c>gty=client-credentials</c>), or its subject is its
    /// client ID followed by <c>@clients</c>.</description></item>
    /// </list>
    /// A token from another authorization server that marks an application token differently counts as a signed-in user:
    /// such a server should put the client ID in the subject.
    /// </summary>
    /// <param name="principal">The principal.</param>
    /// <returns><see langword="true"/> when the principal is an application, not a person.</returns>
    public static bool IsApplication(ClaimsPrincipal principal)
    {
        if (principal is null)
        {
            return false;
        }

        if (principal.HasClaim(claim => claim.Type is ApiKeyClaimType or HostKeyClaimType ||
            (claim.Type == OpenIdEntityTypeClaimType && claim.Value == OpenIdApplicationEntityType)))
        {
            return true;
        }

        if (HasClaimValue(principal, IdentityTypeClaimType, AppIdentityType) ||
            HasClaimValue(principal, MappedIdentityTypeClaimType, AppIdentityType) ||
            HasClaimValue(principal, GrantTypeClaimType, ClientCredentialsGrantType))
        {
            return true;
        }

        var clientId = principal.FindFirst(ClientIdClaimType)?.Value ?? principal.FindFirst(AuthorizedPartyClaimType)?.Value;
        var subject = principal.FindFirst(SubjectClaimType)?.Value ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        // A subject equal to the object ID (oid) is not a sign of an app: an Azure AD B2C user's subject is their object ID.
        return !string.IsNullOrEmpty(subject) &&
            !string.IsNullOrEmpty(clientId) &&
            (string.Equals(subject, clientId, StringComparison.Ordinal) ||
             string.Equals(subject, clientId + ClientSubjectSuffix, StringComparison.Ordinal));
    }

    private static bool HasClaimValue(ClaimsPrincipal principal, string claimType, string value)
        => principal.HasClaim(claim => claim.Type == claimType && string.Equals(claim.Value, value, StringComparison.OrdinalIgnoreCase));
}
