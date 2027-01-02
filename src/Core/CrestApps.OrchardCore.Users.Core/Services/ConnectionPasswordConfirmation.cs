using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Core.Security;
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
/// of it is kept, in the distributed cache of the tenant. A link holds a short random name of the request, because a model
/// has to copy it letter by letter, and only the person it was made for can use it.
/// </summary>
public sealed class ConnectionPasswordConfirmation : IConnectionPasswordConfirmation
{
    private const string CacheKeyPrefix = "crestapps-password-confirmed:";

    private const string RequestKeyPrefix = "crestapps-password-request:";

    // 22 characters in the link: short enough to copy from a chat, and too many to guess.
    private const int TokenBytes = 16;

    // The authorization an OpenID token was issued under. It stays the same when the application renews its token.
    private const string AuthorizationIdClaimType = "oi_au_id";

    private static readonly string[] _clientClaimTypes = ["client_id", "oi_prst", "azp"];

    private readonly IPasswordConfirmation _confirmation;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IDistributedCache _cache;
    private readonly IOptionsMonitor<CookieAuthenticationOptions> _cookieOptions;
    private readonly LinkGenerator _linkGenerator;
    private readonly ShellSettings _shellSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionPasswordConfirmation"/> class.
    /// </summary>
    /// <param name="confirmation">The confirmation of the person's browser.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the connection.</param>
    /// <param name="cache">The distributed cache, which holds the confirmations and who asked for one.</param>
    /// <param name="cookieOptions">The options of the sign-in cookie.</param>
    /// <param name="linkGenerator">The link generator, for the confirmation page.</param>
    /// <param name="shellSettings">The tenant.</param>
    public ConnectionPasswordConfirmation(
        IPasswordConfirmation confirmation,
        IHttpContextAccessor httpContextAccessor,
        IDistributedCache cache,
        IOptionsMonitor<CookieAuthenticationOptions> cookieOptions,
        LinkGenerator linkGenerator,
        ShellSettings shellSettings)
    {
        _confirmation = confirmation;
        _httpContextAccessor = httpContextAccessor;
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
    public async Task<string> GetConfirmationUrlAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (GetUserId(user) is not { } userId || GetConnection(user) is not { } connection)
        {
            return null;
        }

        var token = SecretTokens.Create(TokenBytes);

        await _cache.SetAsync(GetRequestKey(token), JsonSerializer.SerializeToUtf8Bytes(connection with { UserId = userId }), new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _confirmation.Window,
        }, cancellationToken);

        return _linkGenerator.GetUriByAction(_httpContextAccessor.HttpContext, "Index", "PasswordConfirmation", new { area = UsersConstants.Feature.Area, connection = token });
    }

    /// <inheritdoc />
    public async Task<PasswordConfirmationRequest> ReadAsync(ClaimsPrincipal user, string token, CancellationToken cancellationToken = default)
    {
        return await FindAsync(user, token, cancellationToken) is { } connection
            ? new PasswordConfirmationRequest { IsBrowser = connection.IsBrowser, Client = connection.Client }
            : null;
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(ClaimsPrincipal user, string token, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(user, token, cancellationToken) is not { } connection)
        {
            return false;
        }

        await _cache.SetAsync(GetCacheKey(connection.UserId, connection.Key), [1], new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _confirmation.Window,
        }, cancellationToken);

        return true;
    }

    private async Task<Connection> FindAsync(ClaimsPrincipal user, string token, CancellationToken cancellationToken)
    {
        // Nothing is kept of a link that expired or is from another site.
        if (string.IsNullOrEmpty(token) || GetUserId(user) is not { } userId || await _cache.GetAsync(GetRequestKey(token), cancellationToken) is not { } value)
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

        // Only a token signs an application in. A proxy in front of the site can add a header of its own to a browser's request.
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var authorizationId = user.FindFirstValue(AuthorizationIdClaimType);

            return new Connection(
                null,
                SecretTokens.Hash(string.IsNullOrEmpty(authorizationId) ? "token|" + authorization : "authorization|" + authorizationId),
                false,
                _clientClaimTypes.Select(user.FindFirstValue).FirstOrDefault(client => !string.IsNullOrEmpty(client)));
        }

        var options = _cookieOptions.Get(IdentityConstants.ApplicationScheme);
        var cookie = string.IsNullOrEmpty(options.Cookie.Name)
            ? null
            : (options.CookieManager ?? new ChunkingCookieManager()).GetRequestCookie(httpContext, options.Cookie.Name);

        return string.IsNullOrEmpty(cookie)
            ? null
            : new Connection(null, SecretTokens.Hash("browser|" + cookie), true, null);
    }

    private string GetCacheKey(string userId, string connectionKey)
        => CacheKeyPrefix + SecretTokens.Hash($"{_shellSettings.Name}|{userId}|{connectionKey}");

    private string GetRequestKey(string token)
        => RequestKeyPrefix + SecretTokens.Hash($"{_shellSettings.Name}|{token}");

    private static string GetUserId(ClaimsPrincipal user)
        => user?.Identity?.IsAuthenticated == true && user.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId ? userId : null;

    private sealed record Connection(string UserId, string Key, bool IsBrowser, string Client);
}
