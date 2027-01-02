using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Core.Services;

/// <summary>
/// Issues and verifies the secret that proves a guest owns a pending session, and carries it in a
/// data-protected cookie.
/// </summary>
/// <remarks>
/// The obvious way to recognize a returning guest is their IP address and user agent, and it does not work.
/// Everyone behind one office router, one mobile carrier NAT, or one corporate proxy shares an address, and
/// a browser's user agent is neither secret nor unique, so that pair identifies a population rather than a
/// person. Worse, both are supplied by the caller, so anyone who can observe or guess them can resume a
/// stranger's checkout and read the contact details and amounts on it.
///
/// A high-entropy random token fixes that: only the browser that started the session is ever given it. Only
/// its SHA-256 hash is stored, so a leaked database does not hand an attacker the ability to resume live
/// sessions, and comparison is done in fixed time so the hash cannot be recovered a byte at a time.
/// </remarks>
public sealed class GuestSessionTokenManager
{
    private const int TokenByteLength = 32;

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="GuestSessionTokenManager"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor used to read and write the cookie.</param>
    /// <param name="dataProtectionProvider">The provider used to encrypt and integrity-protect the cookie.</param>
    /// <param name="clock">The clock the cookie's expiry is counted from.</param>
    public GuestSessionTokenManager(
        IHttpContextAccessor httpContextAccessor,
        IDataProtectionProvider dataProtectionProvider,
        IClock clock)
    {
        _httpContextAccessor = httpContextAccessor;
        _dataProtectionProvider = dataProtectionProvider;
        _clock = clock;
    }

    /// <summary>
    /// Creates a new ownership token for a session, stores it in the visitor's cookie, and returns the hash
    /// to persist on the session itself.
    /// </summary>
    /// <param name="scope">The cookie scope, which keeps one feature's tokens out of another's cookie.</param>
    /// <param name="sessionId">The session the token proves ownership of.</param>
    /// <returns>The SHA-256 hash of the issued token, or <see langword="null"/> when there is no request to
    /// write a cookie to.</returns>
    public string Issue(GuestSessionTokenScope scope, string sessionId)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null)
        {
            return null;
        }

        var token = SecretTokens.Create(TokenByteLength);

        var tokens = ReadTokens(scope, httpContext);

        tokens[sessionId] = token;

        WriteTokens(scope, httpContext, tokens);

        return Hash(token);
    }

    /// <summary>
    /// Returns whether the current visitor holds the token that matches the stored hash.
    /// </summary>
    /// <param name="scope">The cookie scope.</param>
    /// <param name="sessionId">The session being resumed.</param>
    /// <param name="storedHash">The hash stored on the session.</param>
    public bool Verify(GuestSessionTokenScope scope, string sessionId, string storedHash)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (string.IsNullOrEmpty(sessionId) || string.IsNullOrEmpty(storedHash))
        {
            // A session with no stored hash cannot be proven to belong to anyone, so nobody may resume it.
            return false;
        }

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null)
        {
            return false;
        }

        return ReadTokens(scope, httpContext).TryGetValue(sessionId, out var token) && Matches(token, storedHash);
    }

    private static bool Matches(string token, string storedHash)
        => !string.IsNullOrEmpty(token) &&
            CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(Hash(token)),
                Encoding.UTF8.GetBytes(storedHash));

    /// <summary>
    /// Gets the hash of the token this browser holds for a session, or <see langword="null"/> when it holds
    /// none. It finds a record that belongs to the browser without knowing the record's identifier first, such
    /// as a visitor's cart.
    /// </summary>
    /// <param name="scope">The cookie and protection the tokens are kept in.</param>
    /// <param name="sessionId">The key the token was issued under.</param>
    public string GetHash(GuestSessionTokenScope scope, string sessionId)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null || string.IsNullOrEmpty(sessionId))
        {
            return null;
        }

        return ReadTokens(scope, httpContext).TryGetValue(sessionId, out var token) && !string.IsNullOrEmpty(token)
            ? Hash(token)
            : null;
    }

    /// <summary>
    /// Lets this browser go on with a session that replaced one of its own and took over that one's stored hash: the token
    /// it holds for the one before counts for this one too.
    /// </summary>
    /// <param name="scope">The cookie scope.</param>
    /// <param name="sessionId">The session that replaced another one.</param>
    /// <param name="storedHash">The hash stored on it.</param>
    /// <returns>Whether this browser holds a token that matches the stored hash.</returns>
    public bool CarryOver(GuestSessionTokenScope scope, string sessionId, string storedHash)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null || string.IsNullOrEmpty(storedHash))
        {
            return false;
        }

        var tokens = ReadTokens(scope, httpContext);
        var token = tokens.Values.FirstOrDefault(value => Matches(value, storedHash));

        if (token is null)
        {
            return false;
        }

        if (!tokens.TryGetValue(sessionId, out var current) || !string.Equals(current, token, StringComparison.Ordinal))
        {
            tokens[sessionId] = token;

            WriteTokens(scope, httpContext, tokens);
        }

        return true;
    }

    /// <summary>
    /// Removes the token for a session, so a completed or abandoned session can no longer be resumed from
    /// this browser.
    /// </summary>
    /// <param name="scope">The cookie scope.</param>
    /// <param name="sessionId">The session to forget.</param>
    public void Revoke(GuestSessionTokenScope scope, string sessionId)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null || string.IsNullOrEmpty(sessionId))
        {
            return;
        }

        var tokens = ReadTokens(scope, httpContext);

        if (tokens.Remove(sessionId))
        {
            WriteTokens(scope, httpContext, tokens);
        }
    }

    /// <summary>
    /// Returns the SHA-256 hash of a token, in the form stored on a session.
    /// </summary>
    /// <param name="token">The raw token.</param>
    public static string Hash(string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);

        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    // An API endpoint has no cookies to rely on: an app or a headless storefront sends the same protected value in a
    // header, and gets it back in the same header. Browser pages keep using the cookie.
    private static bool UsesHeader(GuestSessionTokenScope scope, HttpContext httpContext)
        => !string.IsNullOrEmpty(scope.HeaderName) &&
            httpContext.GetEndpoint()?.Metadata.GetMetadata<GuestSessionTokenHeaderTransport>() is not null;

    // A token written earlier in this request only reaches the response, so the request cookie (or header) still
    // holds the old set. Without remembering what was written, a second call in the same request would not see the
    // first token: a visitor adding two products at once would get two guest carts and keep only the last.
    private static string GetWrittenTokensKey(GuestSessionTokenScope scope)
        => "GuestSessionTokens:" + scope.ProtectorPurpose;

    private Dictionary<string, string> ReadTokens(GuestSessionTokenScope scope, HttpContext httpContext)
    {
        if (httpContext.Items.TryGetValue(GetWrittenTokensKey(scope), out var written) && written is Dictionary<string, string> writtenTokens)
        {
            return new Dictionary<string, string>(writtenTokens, StringComparer.Ordinal);
        }

        var value = UsesHeader(scope, httpContext)
            ? httpContext.Request.Headers[scope.HeaderName].ToString()
            : httpContext.Request.Cookies.TryGetValue(scope.CookieName, out var cookie) ? cookie : null;

        if (string.IsNullOrEmpty(value))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        try
        {
            var json = _dataProtectionProvider.CreateProtector(scope.ProtectorPurpose).Unprotect(value);

            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            // A tampered, truncated, or key-rotated cookie proves nothing. Treating it as empty means the
            // visitor simply cannot resume, which is the safe outcome.
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private void WriteTokens(GuestSessionTokenScope scope, HttpContext httpContext, Dictionary<string, string> tokens)
    {
        // Only the most recent sessions are worth carrying. Without a cap, a visitor who starts many
        // checkouts would grow the cookie until the browser silently dropped it and nobody could resume.
        if (tokens.Count > scope.MaxSessions)
        {
            foreach (var key in tokens.Keys.Take(tokens.Count - scope.MaxSessions).ToArray())
            {
                tokens.Remove(key);
            }
        }

        httpContext.Items[GetWrittenTokensKey(scope)] = new Dictionary<string, string>(tokens, StringComparer.Ordinal);

        var protectedValue = _dataProtectionProvider.CreateProtector(scope.ProtectorPurpose).Protect(JsonSerializer.Serialize(tokens));

        if (UsesHeader(scope, httpContext))
        {
            httpContext.Response.Headers[scope.HeaderName] = protectedValue;

            return;
        }

        httpContext.Response.Cookies.Append(scope.CookieName, protectedValue, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = httpContext.Request.IsHttps,
            Expires = new DateTimeOffset(DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc)).Add(scope.Lifetime),
        });
    }
}

/// <summary>
/// Identifies the cookie one feature's guest ownership tokens live in.
/// </summary>
/// <param name="CookieName">The cookie name.</param>
/// <param name="ProtectorPurpose">The data-protection purpose, which must be unique per feature so one
/// feature's cookie cannot be replayed as another's.</param>
/// <param name="Lifetime">How long the cookie lives.</param>
/// <param name="MaxSessions">How many sessions the cookie remembers.</param>
public sealed record GuestSessionTokenScope(
    string CookieName,
    string ProtectorPurpose,
    TimeSpan Lifetime,
    int MaxSessions = 10,
    string HeaderName = null);

/// <summary>
/// Marks an endpoint whose callers prove they own a guest session with a header rather than a cookie, such as a
/// headless storefront or an app. The token travels in the scope's <see cref="GuestSessionTokenScope.HeaderName"/>,
/// in the request and in the response that issues or changes it, and no cookie is read or written.
/// </summary>
public sealed class GuestSessionTokenHeaderTransport
{
    public static readonly GuestSessionTokenHeaderTransport Instance = new();

    private GuestSessionTokenHeaderTransport()
    {
    }
}
