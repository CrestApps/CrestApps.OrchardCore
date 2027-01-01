using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;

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

    // The claim that names the role whose permissions an AI service identity holds. A key that stands for no one in
    // particular (a browser key, a key without roles) holds only the Anonymous role's.
    private const string ServiceRoleClaimType = "crestapps:ai_service_role";

    // Orchard Core's OpenID Connect server marks the token of an application, as opposed to a user, with this claim.
    private const string OpenIdEntityTypeClaimType = "oc:entyp";

    private const string OpenIdApplicationEntityType = "application";

    private const string ClientIdClaimType = "client_id";

    // Okta names the client of an access token in cid.
    private const string OktaClientIdClaimType = "cid";

    private const string AuthorizedPartyClaimType = "azp";

    private const string SubjectClaimType = "sub";

    // Microsoft Entra ID marks an app-only token with idtyp=app (the optional claim, or its mapped type).
    private const string IdentityTypeClaimType = "idtyp";

    private const string MappedIdentityTypeClaimType = "http://schemas.microsoft.com/identity/claims/identitytype";

    private const string AppIdentityType = "app";

    // Without idtyp, an Entra ID app-only token still differs from a delegated one: it carries no delegated scopes (scp),
    // with the client in appid (v1) or azp (v2) and the tenant in tid. It carries the app roles granted to the client
    // (roles) when it has any, but Entra ID issues one without roles too. Each claim is also read under the type the JWT
    // handler maps it to when inbound claim mapping is on.
    private const string ScopeClaimType = "scp";

    private const string MappedScopeClaimType = "http://schemas.microsoft.com/identity/claims/scope";

    private const string AppIdClaimType = "appid";

    private const string TenantIdClaimType = "tid";

    private const string MappedTenantIdClaimType = "http://schemas.microsoft.com/identity/claims/tenantid";

    // Keycloak signs a client credentials token in as the client's service account user, whose user name it always
    // writes as "service-account-<client_id>"; its subject is that user's ID, not the client ID.
    private const string PreferredUserNameClaimType = "preferred_username";

    private const string KeycloakServiceAccountPrefix = "service-account-";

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
    /// Gets the caller a save is made for, in a handler or validator that a page, an API request and a tool call all run.
    /// Such a class must not read the request alone: a chat run goes on for a while after its connection closes, with its
    /// caller in the user accessor and no request left, so a check that trusts work with no user would let it through.
    /// </summary>
    /// <param name="userAccessors">The registered user accessors; none when the AI building blocks are off.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <returns>The caller, or <see langword="null"/> when there is none, such as at setup or in a background task.</returns>
    public static ClaimsPrincipal Get(IEnumerable<IUserAccessor> userAccessors, IHttpContextAccessor httpContextAccessor)
        => userAccessors?.LastOrDefault()?.User ?? httpContextAccessor?.HttpContext?.User;

    /// <summary>
    /// Gets the caller when they are signed in as someone: a signed-in user, or a service with rights of its own, such as a
    /// server API key with roles, an OpenID application or an AI service identity. A key that stands for no one in
    /// particular (<see cref="IsVisitorKey"/>) is a visitor here, as it is for the access gate, so its callers are never
    /// taken for one shared signed-in user. Use <see cref="IsSignedInUser(IServiceProvider)"/> where only a person counts.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns>The caller, or <see langword="null"/> for a visitor and for a call nobody makes.</returns>
    public static ClaimsPrincipal GetSignedIn(IServiceProvider services)
    {
        return Get(services) is { Identity.IsAuthenticated: true } user && !IsVisitorKey(user)
            ? user
            : null;
    }

    /// <summary>
    /// Gets the principal whose rights a tool open to visitors reads records with: the caller when they are signed in as
    /// someone (<see cref="GetSignedIn"/>), otherwise an anonymous visitor. A record restricted to the Authenticated role
    /// is refused to a key that stands for no one, although the key itself is authenticated.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <returns>The caller, or a principal that is not authenticated.</returns>
    public static ClaimsPrincipal GetRightsHolder(IServiceProvider services)
        => GetSignedIn(services) ?? new ClaimsPrincipal(new ClaimsIdentity());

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
    /// Determines whether a principal is a key that stands for no one in particular: a browser API key, or an API key or
    /// host key without a role. It is authenticated, but it holds only what a visitor may do, and every caller of the key
    /// has the same user ID.
    /// </summary>
    /// <param name="principal">The principal.</param>
    /// <returns><see langword="true"/> for a key that acts as a visitor.</returns>
    public static bool IsVisitorKey(ClaimsPrincipal principal)
    {
        var actsAsVisitor = false;

        foreach (var claim in principal?.FindAll(ServiceRoleClaimType) ?? [])
        {
            if (!string.Equals(claim.Value, OrchardCoreConstants.Roles.Anonymous, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            actsAsVisitor = true;
        }

        return actsAsVisitor;
    }

    /// <summary>
    /// Determines whether a principal is an API key, a host key or an OpenID application that signed in without a user.
    /// An OpenID token is an application's when Orchard Core marks it so (<c>oc:entyp</c>), or, from another
    /// authorization server:
    /// <list type="bullet">
    /// <item><description>its subject is its client ID (the client credentials grant, RFC 9068 section 2.2; Keycloak with
    /// that mapping, Orchard Core), the client being named in <c>client_id</c>, <c>azp</c> or Okta's <c>cid</c>;</description></item>
    /// <item><description>Microsoft Entra ID marks it as an app's token (<c>idtyp=app</c>, an optional claim the app
    /// registration must turn on);</description></item>
    /// <item><description>a Microsoft Entra ID token without <c>idtyp</c> carries no delegated scopes (<c>scp</c>) and names
    /// its client (<c>appid</c> or <c>azp</c>) and its tenant (<c>tid</c>): a delegated access token always carries
    /// <c>scp</c>, and an app-only token never does, with or without app roles (<c>roles</c>). A subject equal to the
    /// object ID (<c>oid</c>) is not a sign: an Azure AD B2C user's subject is their object ID;</description></item>
    /// <item><description>Keycloak signs it in as the client's service account, whose user name
    /// (<c>preferred_username</c>) starts with <c>service-account-</c>;</description></item>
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

        if (IsEntraAppOnlyToken(principal) || IsKeycloakServiceAccount(principal))
        {
            return true;
        }

        var clientId = principal.FindFirst(ClientIdClaimType)?.Value ??
            principal.FindFirst(AuthorizedPartyClaimType)?.Value ??
            principal.FindFirst(OktaClientIdClaimType)?.Value;
        var subject = principal.FindFirst(SubjectClaimType)?.Value ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        // A subject equal to the object ID (oid) is not a sign of an app: an Azure AD B2C user's subject is their object ID.
        return !string.IsNullOrEmpty(subject) &&
            !string.IsNullOrEmpty(clientId) &&
            (string.Equals(subject, clientId, StringComparison.Ordinal) ||
             string.Equals(subject, clientId + ClientSubjectSuffix, StringComparison.Ordinal));
    }

    private static bool IsEntraAppOnlyToken(ClaimsPrincipal principal)
    {
        // A delegated token (a user signed in through the client) always carries scp, also when the user has app roles; an
        // app-only token never does, whether or not the client was granted app roles.
        if (principal.HasClaim(claim => claim.Type is ScopeClaimType or MappedScopeClaimType))
        {
            return false;
        }

        return principal.HasClaim(claim => (claim.Type is AppIdClaimType or AuthorizedPartyClaimType) && !string.IsNullOrEmpty(claim.Value)) &&
            principal.HasClaim(claim => (claim.Type is TenantIdClaimType or MappedTenantIdClaimType) && !string.IsNullOrEmpty(claim.Value));
    }

    private static bool IsKeycloakServiceAccount(ClaimsPrincipal principal)
        => principal.HasClaim(claim => claim.Type == PreferredUserNameClaimType &&
            claim.Value is { Length: > 0 } userName &&
            userName.StartsWith(KeycloakServiceAccountPrefix, StringComparison.OrdinalIgnoreCase));

    private static bool HasClaimValue(ClaimsPrincipal principal, string claimType, string value)
        => principal.HasClaim(claim => claim.Type == claimType && string.Equals(claim.Value, value, StringComparison.OrdinalIgnoreCase));
}
