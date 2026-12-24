using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.ApiKeys;

/// <summary>
/// API keys and scopes for the AI API: making and checking keys, and checking that a caller may use an area of the API.
/// </summary>
public static class AIApiKeys
{
    /// <summary>
    /// The authentication scheme of API keys.
    /// </summary>
    public const string Scheme = "AIApiKey";

    /// <summary>
    /// The schemes the AI API accepts: Orchard Core's API tokens and API keys.
    /// </summary>
    public const string ApiSchemes = OrchardCoreConstants.AuthenticationSchemes.Api + "," + Scheme;

    /// <summary>
    /// The header an API key is sent in. <c>Authorization: Bearer</c> works too.
    /// </summary>
    public const string HeaderName = "X-Api-Key";

    /// <summary>
    /// The start of a server key.
    /// </summary>
    public const string ServerKeyStart = "cak_";

    /// <summary>
    /// The start of a browser key.
    /// </summary>
    public const string BrowserKeyStart = "cpk_";

    /// <summary>
    /// The claim that holds a scope. OpenID tokens carry theirs in the same claim type.
    /// </summary>
    public const string ScopeClaimType = "scope";

    /// <summary>
    /// The claim that holds the key's id.
    /// </summary>
    public const string KeyClaimType = "crestapps_api_key";

    /// <summary>
    /// The claim that holds a profile a browser key may chat with.
    /// </summary>
    public const string ProfileClaimType = "crestapps_api_key_profile";

    /// <summary>
    /// The claim that marks a caller signed in with the one API key a host, such as the MCP server, is configured with.
    /// </summary>
    public const string HostKeyClaimType = "crestapps_host_api_key";

    /// <summary>
    /// The fewest characters the key of the MCP server or the A2A host may have, so that the key can't be guessed and its
    /// hash, which leaves the site in a settings export, can't be guessed back.
    /// </summary>
    public const int MinimumHostKeyLength = 32;

    private const string ScopePrefix = "ai.";

    // OpenIddict keeps the scopes of a validated token in its own claim type.
    private const string OpenIddictScopeClaimType = "oi_scp";

    private const int PrefixLength = 12;

    // The hash of an empty key, as before: an empty key never matches a stored hash.
    private const string EmptyHash = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>
    /// Determines whether the key of the MCP server or the A2A host, given in plain text, is shorter than
    /// <see cref="MinimumHostKeyLength"/>.
    /// </summary>
    /// <param name="apiKey">The key in plain text.</param>
    /// <returns><see langword="true"/> when a key is given and it is too short.</returns>
    public static bool IsHostKeyTooShort(string apiKey)
        => !string.IsNullOrWhiteSpace(apiKey) && apiKey.Trim().Length < MinimumHostKeyLength;

    /// <summary>
    /// Makes a new key.
    /// </summary>
    /// <param name="kind">The kind of key.</param>
    /// <returns>The key, its prefix and its hash.</returns>
    public static (string Key, string Prefix, string Hash) Generate(AIApiKeyKind kind)
    {
        var start = kind == AIApiKeyKind.Browser ? BrowserKeyStart : ServerKeyStart;
        var key = start + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4)) + "_" + SecretTokens.Create(24);

        return (key, GetPrefix(key), Hash(key));
    }

    /// <summary>
    /// Gets the part of a key that finds it.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The prefix, or <see langword="null"/> when it is not a key.</returns>
    public static string GetPrefix(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length <= PrefixLength ||
            !(key.StartsWith(ServerKeyStart, StringComparison.Ordinal) || key.StartsWith(BrowserKeyStart, StringComparison.Ordinal)))
        {
            return null;
        }

        return key[..PrefixLength];
    }

    /// <summary>
    /// Hashes a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The lowercase hex SHA-256 hash.</returns>
    public static string Hash(string key)
        => string.IsNullOrEmpty(key) ? EmptyHash : SecretTokens.Hash(key);

    /// <summary>
    /// Checks a key against the one stored.
    /// </summary>
    /// <param name="stored">The stored key.</param>
    /// <param name="key">The key sent.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>Whether the key works.</returns>
    public static bool Matches(AIApiKey stored, string key, DateTime nowUtc)
    {
        if (stored is null || !stored.Enabled || (stored.ExpiresUtc is { } expires && expires <= nowUtc))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(stored.Hash ?? string.Empty), Encoding.ASCII.GetBytes(Hash(key)));
    }

    /// <summary>
    /// Checks that a browser key is used from one of its web sites.
    /// </summary>
    /// <param name="stored">The key.</param>
    /// <param name="origin">The request's <c>Origin</c> header.</param>
    /// <returns>Whether the key may be used from there.</returns>
    public static bool AllowsOrigin(AIApiKey stored, string origin)
    {
        if (stored.Kind != AIApiKeyKind.Browser)
        {
            return true;
        }

        if (string.IsNullOrEmpty(origin))
        {
            return false;
        }

        return stored.AllowedOrigins.Any(allowed => string.Equals(allowed?.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Determines whether a caller is an API key or another application, not a person who signed in.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <returns><see langword="true"/> when the caller is an application.</returns>
    public static bool IsApplication(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return AIToolCallerPrincipal.IsApplication(user);
    }

    /// <summary>
    /// Gets the roles of a server key that it may act as: those a service identity may act as, never the Administrator
    /// role, nor a role that holds a security-critical permission or one that runs the site. A browser key acts as none.
    /// </summary>
    /// <param name="stored">The key.</param>
    /// <param name="roles">The service identity roles, or <see langword="null"/> when the Roles feature is off.</param>
    /// <returns>The roles the key may act as.</returns>
    public static async Task<IReadOnlyList<string>> GetUsableRolesAsync(AIApiKey stored, AIServiceIdentityRoles roles)
    {
        ArgumentNullException.ThrowIfNull(stored);

        var usable = new List<string>();

        if (stored.Kind == AIApiKeyKind.Browser || roles is null)
        {
            return usable;
        }

        foreach (var role in (stored.Roles ?? []).Where(role => !string.IsNullOrEmpty(role)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await roles.IsUsableAsync(role))
            {
                usable.Add(role);
            }
        }

        return usable;
    }

    /// <summary>
    /// Builds the caller a key signs in: the key's identity, which carries its scopes and profiles but grants no
    /// permission, and what the key may do. A browser key, which is public, acts as a visitor. A server key acts as each of
    /// its roles that a service identity may act as, with exactly those roles' permissions, or as a visitor when none
    /// is left. Never the Authenticated role's permissions, which an authenticated identity would otherwise get.
    /// </summary>
    /// <param name="stored">The key.</param>
    /// <param name="usableRoles">
    /// The key's roles a service identity may act as (see <see cref="GetUsableRolesAsync"/>);
    /// any other name is ignored.
    /// </param>
    /// <returns>The caller.</returns>
    public static ClaimsPrincipal CreatePrincipal(AIApiKey stored, IEnumerable<string> usableRoles)
    {
        ArgumentNullException.ThrowIfNull(stored);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "apikey:" + stored.ItemId),
            new(ClaimTypes.Name, stored.Name ?? stored.Prefix ?? "API key"),
            new(KeyClaimType, stored.ItemId ?? string.Empty),
        };

        if (stored.Kind == AIApiKeyKind.Browser)
        {
            // A browser key only chats with its profiles: no roles, no other scope. It is public, so the tools of the
            // profiles treat its caller as a visitor (AIToolCallerPrincipal.IsVisitorKey).
            claims.Add(new Claim(ScopeClaimType, ScopePrefix + Scopes.Chat));
            claims.AddRange(stored.AllowedProfileIds.Where(id => !string.IsNullOrEmpty(id)).Select(id => new Claim(ProfileClaimType, id)));
        }
        else
        {
            claims.AddRange(stored.Scopes.Where(Scopes.All.Contains).Select(scope => new Claim(ScopeClaimType, ScopePrefix + scope)));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme, ClaimTypes.Name, ClaimTypes.Role));
        var keyRoles = new HashSet<string>((stored.Roles ?? []).Where(role => !string.IsNullOrEmpty(role)), StringComparer.OrdinalIgnoreCase);
        var roles = stored.Kind == AIApiKeyKind.Browser
            ? []
            : (usableRoles ?? []).Where(keyRoles.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        if (roles.Length == 0)
        {
            principal.AddIdentity(AIServiceIdentityPrincipals.CreateVisitorIdentity(stored.Name ?? stored.Prefix));

            return principal;
        }

        foreach (var role in roles)
        {
            principal.AddIdentities(AIServiceIdentityPrincipals.CreateRolePrincipal(AIServiceIdentityKind.Other, role).Identities);
        }

        return principal;
    }

    /// <summary>
    /// Checks that a caller may use an area of the API and has the permission.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContext">The request.</param>
    /// <param name="scope">The area, from <see cref="Scopes"/>.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="resource">The resource the permission is checked on, if any.</param>
    /// <returns>Whether the caller may go on.</returns>
    public static async Task<bool> AuthorizeAsync(IAuthorizationService authorizationService, HttpContext httpContext, string scope, Permission permission, object resource = null)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(httpContext);

        return AllowsScope(httpContext.User, scope) &&
            await authorizationService.AuthorizeAsync(httpContext.User, permission, resource);
    }

    /// <summary>
    /// Checks that a caller may use an area of the API. A key may use only its scopes. An OpenID token with no
    /// <c>ai.</c> scope may use every area, so existing clients keep working; one with <c>ai.</c> scopes only those.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <param name="scope">The area, from <see cref="Scopes"/>.</param>
    /// <returns>Whether the caller may use it.</returns>
    public static bool AllowsScope(ClaimsPrincipal user, string scope)
    {
        if (user is null)
        {
            return false;
        }

        var scopes = user.Claims
            .Where(claim => claim.Type is ScopeClaimType or OpenIddictScopeClaimType)
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(value => value.StartsWith(ScopePrefix, StringComparison.Ordinal))
            .ToList();

        if (scopes.Count == 0)
        {
            return !user.HasClaim(claim => claim.Type == KeyClaimType);
        }

        return scopes.Contains(ScopePrefix + scope, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets whether the caller is a browser key that may chat with a profile.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <param name="profileId">The profile.</param>
    /// <returns>Whether it may.</returns>
    public static bool BrowserKeyAllowsProfile(ClaimsPrincipal user, string profileId)
        => !string.IsNullOrEmpty(profileId) &&
            user?.HasClaim(ProfileClaimType, profileId) == true;

    /// <summary>
    /// Whether a check asks if a browser key may chat with a profile the key names, which the key itself decides: it names
    /// the profiles it may chat with, whatever its roles hold.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <param name="permissionName">The name of the permission checked.</param>
    /// <param name="resource">The record it is checked for.</param>
    /// <returns><see langword="true"/> when the key grants it.</returns>
    public static bool BrowserKeyGrants(ClaimsPrincipal user, string permissionName, object resource)
        => resource is AIProfile profile &&
            permissionName == AIPermissions.QueryAnyAIProfile.Name &&
            BrowserKeyAllowsProfile(user, profile.ItemId) &&
            AllowsScope(user, Scopes.Chat);

    /// <summary>
    /// The areas of the AI API. In OpenID scopes and on keys they read <c>ai.</c> and the area, such as <c>ai.calls</c>.
    /// </summary>
    public static class Scopes
    {
        /// <summary>AI profiles and their versions.</summary>
        public const string Profiles = "profiles";

        /// <summary>Conversations, their analysis and evaluations, and simulations.</summary>
        public const string Conversations = "conversations";

        /// <summary>Test cases and test runs.</summary>
        public const string Tests = "tests";

        /// <summary>Starting, watching and controlling AI calls and texts.</summary>
        public const string Calls = "calls";

        /// <summary>Phone numbers and other channel addresses.</summary>
        public const string Numbers = "numbers";

        /// <summary>Data sources, documents and file sources.</summary>
        public const string Knowledge = "knowledge";

        /// <summary>Contact memory.</summary>
        public const string Contacts = "contacts";

        /// <summary>Chatting with a profile.</summary>
        public const string Chat = "chat";

        /// <summary>Recordings and their links.</summary>
        public const string Recordings = "recordings";

        /// <summary>
        /// Every area.
        /// </summary>
        public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
        {
            Profiles, Conversations, Tests, Calls, Numbers, Knowledge, Contacts, Chat, Recordings,
        };
    }
}
