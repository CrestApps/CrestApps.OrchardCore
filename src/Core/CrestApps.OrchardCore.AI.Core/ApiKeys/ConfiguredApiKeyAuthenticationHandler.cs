using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.ApiKeys;

/// <summary>
/// Signs a request in with the one API key a host is configured with, read from the <c>Authorization</c> header as
/// <c>Bearer {key}</c>, <c>ApiKey {key}</c> or the bare key. The A2A host and the MCP server share it; each says
/// whether API-key authentication is on, what the configured key is, and who the signed-in caller is.
/// </summary>
/// <typeparam name="TOptions">The scheme options.</typeparam>
public abstract class ConfiguredApiKeyAuthenticationHandler<TOptions> : AuthenticationHandler<TOptions>
    where TOptions : AuthenticationSchemeOptions, new()
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConfiguredApiKeyAuthenticationHandler{TOptions}"/> class.
    /// </summary>
    /// <param name="options">The scheme options.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <param name="encoder">The URL encoder.</param>
    protected ConfiguredApiKeyAuthenticationHandler(
        IOptionsMonitor<TOptions> options,
        ILoggerFactory loggerFactory,
        UrlEncoder encoder)
        : base(options, loggerFactory, encoder)
    {
    }

    /// <summary>
    /// Gets whether the host is configured to authenticate callers with its API key. When it is not, the handler
    /// does not take part.
    /// </summary>
    protected abstract bool IsApiKeyAuthenticationEnabled { get; }

    /// <summary>
    /// Gets the API key the host is configured with.
    /// </summary>
    protected abstract string ConfiguredApiKey { get; }

    /// <summary>
    /// Reads the API key a request is checked against: <see cref="ConfiguredApiKey"/>, unless the host keeps the key where
    /// it has to be read for each request.
    /// </summary>
    protected virtual ValueTask<string> ReadConfiguredApiKeyAsync()
        => ValueTask.FromResult(ConfiguredApiKey);

    /// <summary>
    /// Gets the identifier given to a caller signed in with the key.
    /// </summary>
    protected abstract string CallerId { get; }

    /// <summary>
    /// Gets the name given to a caller signed in with the key.
    /// </summary>
    protected abstract string CallerName { get; }

    /// <summary>
    /// Reads the key from an <c>Authorization</c> header value: <c>Bearer {key}</c>, <c>ApiKey {key}</c> or the bare
    /// key.
    /// </summary>
    /// <param name="authorizationHeader">The header value.</param>
    /// <returns>The key, or <see langword="null"/> when the header carries none.</returns>
    public static string ReadApiKey(string authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            return null;
        }

        string apiKey;

        if (authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            apiKey = authorizationHeader["Bearer ".Length..].Trim();
        }
        else if (authorizationHeader.StartsWith("ApiKey ", StringComparison.OrdinalIgnoreCase))
        {
            apiKey = authorizationHeader["ApiKey ".Length..].Trim();
        }
        else
        {
            apiKey = authorizationHeader.Trim();
        }

        return apiKey.Length == 0
            ? null
            : apiKey;
    }

    /// <summary>
    /// Compares two keys in constant time, so the time a comparison takes says nothing about how much of a guess was
    /// right.
    /// </summary>
    /// <param name="presented">The key the caller presented.</param>
    /// <param name="configured">The key the host is configured with.</param>
    public static bool KeysMatch(string presented, string configured)
    {
        if (presented is null || configured is null)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(configured));
    }

    /// <summary>
    /// Compares a presented key with the stored SHA-256 hash of the configured key (see <see cref="AIApiKeys.Hash"/>), in
    /// constant time, so a site keeps only the hash of its key.
    /// </summary>
    /// <param name="presented">The key the caller sent.</param>
    /// <param name="storedHash">The stored hash, in hexadecimal.</param>
    /// <returns><see langword="true"/> when the presented key has the stored hash; otherwise <see langword="false"/>.</returns>
    public static bool HashMatches(string presented, string storedHash)
    {
        if (presented is null || string.IsNullOrEmpty(storedHash))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(AIApiKeys.Hash(presented)),
            Encoding.UTF8.GetBytes(storedHash.ToLowerInvariant()));
    }

    /// <summary>
    /// Gets what the key's client is to CrestApps.Core's service identity provider.
    /// </summary>
    protected virtual AIServiceIdentityKind ServiceIdentityKind => AIServiceIdentityKind.Other;

    /// <summary>
    /// Gets the role the settings map the key to.
    /// </summary>
    /// <returns>The role, or <see langword="null"/> when the key acts as a visitor.</returns>
    protected virtual ValueTask<string> GetKeyRoleNameAsync()
        => ValueTask.FromResult<string>(null);

    /// <summary>
    /// Gets whether a key is configured. By default, whether <see cref="ReadConfiguredApiKeyAsync"/> finds one; a handler
    /// that keeps only the hash of its key overrides it. It is asked only for a call that presents a key.
    /// </summary>
    /// <returns><see langword="true"/> when a key is configured; otherwise <see langword="false"/>.</returns>
    protected virtual async ValueTask<bool> HasConfiguredApiKeyAsync()
        => !string.IsNullOrEmpty(await ReadConfiguredApiKeyAsync());

    /// <summary>
    /// Compares the presented key with the configured one in constant time. By default, with the one
    /// <see cref="ReadConfiguredApiKeyAsync"/> finds; a handler that keeps only the hash of its key overrides it, for example with <see cref="HashMatches"/>.
    /// </summary>
    /// <param name="presented">The key the caller sent.</param>
    /// <returns><see langword="true"/> when the key matches; otherwise <see langword="false"/>.</returns>
    protected virtual async ValueTask<bool> MatchesConfiguredApiKeyAsync(string presented)
        => KeysMatch(presented, await ReadConfiguredApiKeyAsync());

    // The identities the key's client gets beside its key identity: the role the settings map the key to, or a visitor.
    private async Task<IEnumerable<ClaimsIdentity>> GetServiceIdentitiesAsync()
    {
        var roleName = await GetKeyRoleNameAsync();

        if (!string.IsNullOrWhiteSpace(roleName) && Context.RequestServices is not null)
        {
            var context = new AIServiceIdentityContext(ServiceIdentityKind, Context.RequestServices);
            context.Properties[AIServiceIdentityPrincipals.RoleNameProperty] = roleName;

            var service = await Context.RequestServices.ResolveAIServiceIdentityAsync(context, Context.RequestAborted);

            if (AIServiceIdentityPrincipals.GetGrantingRole(service) is not null)
            {
                return service.Identities;
            }
        }

        return [AIServiceIdentityPrincipals.CreateVisitorIdentity(CallerName)];
    }

    /// <inheritdoc/>
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!IsApiKeyAuthenticationEnabled)
        {
            return AuthenticateResult.NoResult();
        }

        if (!Request.Headers.TryGetValue("Authorization", out var authorizationHeader))
        {
            return AuthenticateResult.NoResult();
        }

        var apiKey = ReadApiKey(authorizationHeader.ToString());

        if (apiKey is null)
        {
            return AuthenticateResult.NoResult();
        }

        // The configured key is read only for a call that presents one: reading it can mean a call to a secret store,
        // such as an Azure Key Vault, which anonymous calls must not set off.
        if (!await HasConfiguredApiKeyAsync())
        {
            return AuthenticateResult.Fail("API key is not configured on the server.");
        }

        if (!await MatchesConfiguredApiKeyAsync(apiKey))
        {
            return AuthenticateResult.Fail("Invalid API key.");
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, CallerId),
            new Claim(ClaimTypes.Name, CallerName),
            new Claim(ClaimTypes.AuthenticationMethod, Scheme.Name),
            new Claim(AIApiKeys.HostKeyClaimType, CallerId),
        };

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));

        // The key lets its client in; what the client may do is the role the settings map the key to, or what a visitor
        // may do. Never the Authenticated role's permissions, which the key's identity would otherwise get.
        principal.AddIdentities(await GetServiceIdentitiesAsync());

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }
}
