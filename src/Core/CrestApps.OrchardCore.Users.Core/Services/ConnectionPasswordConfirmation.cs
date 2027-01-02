using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Core.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Users.Core.Services;

/// <summary>
/// The default <see cref="IConnectionPasswordConfirmation"/>. A connection is the sign-in it came with: the authorization
/// the person gave an application, the access token when it names none, or the sign-in cookie of their browser. Only a hash
/// of it is kept, in the distributed cache of the tenant, and nobody can confirm for a connection whose link they don't
/// have: the link is protected and holds the person it was made for.
/// </summary>
public sealed class ConnectionPasswordConfirmation : IConnectionPasswordConfirmation
{
    private const string Purpose = "CrestApps.OrchardCore.Users.ConnectionPasswordConfirmation";

    private const string CacheKeyPrefix = "crestapps-password-confirmed:";

    // The authorization an OpenID token was issued under. It stays the same when the application renews its token.
    private const string AuthorizationIdClaimType = "oi_au_id";

    private static readonly string[] _clientClaimTypes = ["client_id", "oi_prst", "azp"];

    private readonly IPasswordConfirmation _confirmation;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly SignedTokenService _tokens;
    private readonly IDistributedCache _cache;
    private readonly IOptionsMonitor<CookieAuthenticationOptions> _cookieOptions;
    private readonly LinkGenerator _linkGenerator;
    private readonly ShellSettings _shellSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionPasswordConfirmation"/> class.
    /// </summary>
    /// <param name="confirmation">The confirmation of the person's browser.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the connection.</param>
    /// <param name="tokens">Signs the tokens of the links.</param>
    /// <param name="cache">The distributed cache, which holds the confirmations.</param>
    /// <param name="cookieOptions">The options of the sign-in cookie.</param>
    /// <param name="linkGenerator">The link generator, for the confirmation page.</param>
    /// <param name="shellSettings">The tenant.</param>
    public ConnectionPasswordConfirmation(
        IPasswordConfirmation confirmation,
        IHttpContextAccessor httpContextAccessor,
        SignedTokenService tokens,
        IDistributedCache cache,
        IOptionsMonitor<CookieAuthenticationOptions> cookieOptions,
        LinkGenerator linkGenerator,
        ShellSettings shellSettings)
    {
        _confirmation = confirmation;
        _httpContextAccessor = httpContextAccessor;
        _tokens = tokens;
        _cache = cache;
        _cookieOptions = cookieOptions;
        _linkGenerator = linkGenerator;
        _shellSettings = shellSettings;
    }

    /// <inheritdoc />
    public async Task<bool> IsConfirmedAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (GetUserId(user) is not { } userId || GetConnection(user) is not { } connection)
        {
            return false;
        }

        // A request with a token can carry cookies too, and those are not what signed it in.
        if (connection.IsBrowser && await _confirmation.IsConfirmedAsync(user, cancellationToken))
        {
            return true;
        }

        return await _cache.GetAsync(GetCacheKey(userId, connection.Key), cancellationToken) is not null;
    }

    /// <inheritdoc />
    public string GetConfirmationUrl(ClaimsPrincipal user)
    {
        if (GetUserId(user) is not { } userId || GetConnection(user) is not { } connection)
        {
            return null;
        }

        var token = _tokens.Protect(Purpose, JsonSerializer.Serialize(connection with { UserId = userId }), _confirmation.Window);

        return _linkGenerator.GetUriByAction(_httpContextAccessor.HttpContext, "Index", "PasswordConfirmation", new { area = UsersConstants.Feature.Area, connection = token });
    }

    /// <inheritdoc />
    public PasswordConfirmationRequest Read(ClaimsPrincipal user, string token)
    {
        return Unprotect(user, token) is { } connection
            ? new PasswordConfirmationRequest { IsBrowser = connection.IsBrowser, Client = connection.Client }
            : null;
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(ClaimsPrincipal user, string token, CancellationToken cancellationToken = default)
    {
        if (Unprotect(user, token) is not { } connection)
        {
            return false;
        }

        await _cache.SetAsync(GetCacheKey(connection.UserId, connection.Key), [1], new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _confirmation.Window,
        }, cancellationToken);

        return true;
    }

    private Connection Unprotect(ClaimsPrincipal user, string token)
    {
        // Nothing comes back from a token that expired, was changed or is from another site.
        if (GetUserId(user) is not { } userId || _tokens.Unprotect(Purpose, token) is not { } value)
        {
            return null;
        }

        var connection = JsonSerializer.Deserialize<Connection>(value);

        return string.Equals(connection.UserId, userId, StringComparison.Ordinal) ? connection : null;
    }

    private Connection GetConnection(ClaimsPrincipal user)
    {
        if (_httpContextAccessor.HttpContext is not { } httpContext)
        {
            return null;
        }

        var authorization = httpContext.Request.Headers.Authorization.ToString();

        if (!string.IsNullOrEmpty(authorization))
        {
            var authorizationId = user.FindFirstValue(AuthorizationIdClaimType);

            return new Connection(
                null,
                Hash(string.IsNullOrEmpty(authorizationId) ? "token|" + authorization : "authorization|" + authorizationId),
                false,
                _clientClaimTypes.Select(user.FindFirstValue).FirstOrDefault(client => !string.IsNullOrEmpty(client)));
        }

        var options = _cookieOptions.Get(IdentityConstants.ApplicationScheme);
        var cookie = string.IsNullOrEmpty(options.Cookie.Name)
            ? null
            : (options.CookieManager ?? new ChunkingCookieManager()).GetRequestCookie(httpContext, options.Cookie.Name);

        return string.IsNullOrEmpty(cookie)
            ? null
            : new Connection(null, Hash("browser|" + cookie), true, null);
    }

    private string GetCacheKey(string userId, string connectionKey)
        => CacheKeyPrefix + Hash($"{_shellSettings.Name}|{userId}|{connectionKey}");

    private static string GetUserId(ClaimsPrincipal user)
        => user?.Identity?.IsAuthenticated == true && user.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId ? userId : null;

    private static string Hash(string text)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private sealed record Connection(string UserId, string Key, bool IsBrowser, string Client);
}
