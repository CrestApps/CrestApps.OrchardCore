using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// The default <see cref="IEmailOAuthTokenService"/>. Access tokens are kept in memory until a minute before they expire;
/// a refresh token the provider rotates is kept again. A provider that answers <c>invalid_grant</c> (consent revoked, the
/// password changed, the token expired) turns the address's sign-in off on its mailbox state and tells its
/// administrators, and every later request is refused without asking the provider again, until someone signs in again.
/// Nothing this service logs or throws holds a token or a secret.
/// </summary>
public sealed class EmailOAuthTokenService : IEmailOAuthTokenService
{
    /// <summary>
    /// The name of the HTTP client the token endpoints are called with.
    /// </summary>
    public const string HttpClientName = "CrestApps.Email.OAuth";

    private static readonly TimeSpan _expiryMargin = TimeSpan.FromMinutes(1);

    private readonly IEnumerable<IEmailOAuthProvider> _providers;
    private readonly IEmailOAuthAppCredentialsSource _credentials;
    private readonly IEmailOAuthRefreshTokenStore _refreshTokens;
    private readonly ICatalog<EmailMailboxSyncState> _syncStates;
    private readonly IEnumerable<IEmailOAuthAlerts> _alerts;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _memoryCache;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthTokenService"/> class.
    /// </summary>
    /// <param name="providers">The OAuth providers.</param>
    /// <param name="credentials">The source of the app registrations' client ids and secrets.</param>
    /// <param name="refreshTokens">The store of the refresh tokens.</param>
    /// <param name="syncStates">The mailbox states, where a sign-in that stopped working is recorded.</param>
    /// <param name="alerts">Who is told when a sign-in stops working.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="memoryCache">The cache of access tokens.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public EmailOAuthTokenService(
        IEnumerable<IEmailOAuthProvider> providers,
        IEmailOAuthAppCredentialsSource credentials,
        IEmailOAuthRefreshTokenStore refreshTokens,
        ICatalog<EmailMailboxSyncState> syncStates,
        IEnumerable<IEmailOAuthAlerts> alerts,
        IHttpClientFactory httpClientFactory,
        IMemoryCache memoryCache,
        IClock clock,
        ILogger<EmailOAuthTokenService> logger)
    {
        _providers = providers;
        _credentials = credentials;
        _refreshTokens = refreshTokens;
        _syncStates = syncStates;
        _alerts = alerts;
        _httpClientFactory = httpClientFactory;
        _memoryCache = memoryCache;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<string> CreateAuthorizationUrlAsync(EmailOAuthConnection connection, string redirectUri, string state, string codeVerifier, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(redirectUri);
        ArgumentException.ThrowIfNullOrEmpty(state);
        ArgumentException.ThrowIfNullOrEmpty(codeVerifier);

        if (!connection.IsConfigured
            || FindProvider(connection.Provider) is not { } provider
            || await _credentials.GetAsync(connection.ConnectionId, cancellationToken) is not { } app)
        {
            return null;
        }

        var query = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["client_id"] = app.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = redirectUri,
            ["scope"] = provider.GetConsentScopes(),
            ["state"] = state,
            ["code_challenge"] = CodeChallenge(codeVerifier),
            ["code_challenge_method"] = "S256",
        };

        foreach (var (name, value) in provider.GetAuthorizationParameters())
        {
            query[name] = value;
        }

        return QueryHelpers.AddQueryString(provider.GetAuthorizationEndpoint(connection.TenantId), query);
    }

    /// <inheritdoc/>
    public async Task<EmailOAuthSignInResult> RedeemCodeAsync(OmnichannelChannelEndpoint address, string code, string codeVerifier, string redirectUri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (!address.TryGet<EmailAddressSettings>(out var settings) || settings.OAuth is not { IsConfigured: true } connection)
        {
            return new EmailOAuthSignInResult(false, null, "The address has no OAuth provider and app registration.");
        }

        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(codeVerifier))
        {
            return new EmailOAuthSignInResult(false, null, "The provider sent no authorization code.");
        }

        if (FindProvider(connection.Provider) is not { } provider || await _credentials.GetAsync(connection.ConnectionId, cancellationToken) is not { } app)
        {
            return new EmailOAuthSignInResult(false, null, "The app registration of the address could not be read.");
        }

        var response = await PostTokenAsync(provider, connection, app, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = codeVerifier,
            ["scope"] = provider.GetConsentScopes(),
        }, cancellationToken);

        if (response.Error is not null)
        {
            _logger.LogWarning("Signing email address '{AddressId}' in with {Provider} failed: {Error}.", address.ItemId.SanitizeLogValue(), provider.Name, response.Error.SanitizeLogValue());

            return new EmailOAuthSignInResult(false, null, $"The provider refused the sign-in ({response.Error}).");
        }

        if (string.IsNullOrEmpty(response.RefreshToken))
        {
            return new EmailOAuthSignInResult(false, null, "The provider sent no refresh token, so the site could not stay signed in. Sign in again and allow offline access.");
        }

        var secretName = string.IsNullOrWhiteSpace(connection.SecretName) ? EmailOAuthConnection.SecretNameFor(address.ItemId) : connection.SecretName;

        await _refreshTokens.SaveAsync(secretName, response.RefreshToken, $"OAuth sign-in of the email address {address.Value}. Kept by the site; do not edit.");

        connection.SecretName = secretName;
        connection.AddressId = address.ItemId;
        connection.Account = response.Account ?? connection.Account;
        connection.Status = EmailOAuthStatus.Connected;
        connection.ConnectedUtc = _clock.UtcNow;
        address.Put(settings);

        // A new sign-in turns a sign-in that had stopped working back on.
        var state = await _syncStates.FindByIdAsync(address.ItemId, cancellationToken);

        if (state is not null && state.OAuthDisabledUtc is not null)
        {
            state.OAuthDisabledUtc = null;
            state.OAuthDisabledReason = null;
            await _syncStates.UpdateAsync(state, cancellationToken);
        }

        Forget(address.ItemId);

        if (response.AccessToken is not null && response.ExpiresIn > 0)
        {
            // The token of the consent is for the provider's first resource; the others are asked for when needed.
            _memoryCache.Set(CacheKey(address.ItemId, EmailOAuthResource.MailApi, connection), response.AccessToken, Lifetime(response.ExpiresIn));
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Email address '{AddressId}' was signed in with {Provider}.", address.ItemId.SanitizeLogValue(), provider.Name);
        }

        return new EmailOAuthSignInResult(true, connection.Account, null);
    }

    /// <inheritdoc/>
    public Task<string> GetAccessTokenAsync(OmnichannelChannelEndpoint address, EmailOAuthResource resource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (!address.TryGet<EmailAddressSettings>(out var settings) || settings.OAuth is not { IsConnected: true } connection)
        {
            throw new EmailOAuthSignInException("The address is not signed in with OAuth.");
        }

        connection.AddressId ??= address.ItemId;

        return GetAccessTokenAsync(connection, resource, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<string> GetAccessTokenAsync(EmailOAuthConnection connection, EmailOAuthResource resource, CancellationToken cancellationToken = default)
    {
        if (connection is not { IsConnected: true } || string.IsNullOrEmpty(connection.AddressId))
        {
            throw new EmailOAuthSignInException("The address is not signed in with OAuth.");
        }

        var addressId = connection.AddressId;
        var key = CacheKey(addressId, resource, connection);

        if (_memoryCache.TryGetValue<string>(key, out var cached) && !string.IsNullOrEmpty(cached))
        {
            return cached;
        }

        var state = await _syncStates.FindByIdAsync(addressId, cancellationToken);

        if (state?.OAuthDisabledUtc is not null)
        {
            throw new EmailOAuthSignInException("The address's OAuth sign-in stopped working; sign in again.") { IsDisabled = true };
        }

        if (FindProvider(connection.Provider) is not { } provider || await _credentials.GetAsync(connection.ConnectionId, cancellationToken) is not { } app)
        {
            throw new EmailOAuthSignInException("The app registration of the address could not be read.");
        }

        var refreshToken = await _refreshTokens.GetAsync(connection.SecretName);

        if (string.IsNullOrEmpty(refreshToken))
        {
            await DisableAsync(addressId, state, "The refresh token is missing from the site's secrets.", cancellationToken);

            throw new EmailOAuthSignInException("The address's refresh token is missing; sign in again.") { IsDisabled = true };
        }

        var response = await PostTokenAsync(provider, connection, app, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["scope"] = provider.GetScopes(resource),
        }, cancellationToken);

        if (response.Error is not null)
        {
            // invalid_grant is final: the consent was revoked, the password changed or the token expired. Anything else
            // (the provider down, a timeout) may pass, so the next attempt asks again.
            if (string.Equals(response.Error, "invalid_grant", StringComparison.Ordinal) || string.Equals(response.Error, "unauthorized_client", StringComparison.Ordinal))
            {
                await DisableAsync(addressId, state, $"The provider refused the refresh token ({response.Error}).", cancellationToken);

                throw new EmailOAuthSignInException("The address's OAuth sign-in stopped working; sign in again.") { IsDisabled = true };
            }

            _logger.LogWarning("Refreshing the OAuth sign-in of email address '{AddressId}' failed: {Error}.", addressId.SanitizeLogValue(), response.Error.SanitizeLogValue());

            throw new EmailOAuthSignInException($"The provider could not give an access token ({response.Error}).");
        }

        // Some providers rotate the refresh token on every use; the old one then stops working.
        if (!string.IsNullOrEmpty(response.RefreshToken) && !string.Equals(response.RefreshToken, refreshToken, StringComparison.Ordinal))
        {
            await _refreshTokens.SaveAsync(connection.SecretName, response.RefreshToken, $"OAuth sign-in of the email address {connection.Account}. Kept by the site; do not edit.");
        }

        _memoryCache.Set(key, response.AccessToken, Lifetime(response.ExpiresIn));

        return response.AccessToken;
    }

    /// <summary>
    /// Makes the PKCE challenge of a verifier (S256).
    /// </summary>
    /// <param name="codeVerifier">The verifier.</param>
    /// <returns>The challenge.</returns>
    public static string CodeChallenge(string codeVerifier)
        => WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

    /// <summary>
    /// Makes a new PKCE verifier.
    /// </summary>
    /// <returns>The verifier.</returns>
    public static string NewCodeVerifier()
        => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(48));

    private async Task DisableAsync(string addressId, EmailMailboxSyncState state, string reason, CancellationToken cancellationToken)
    {
        state ??= new EmailMailboxSyncState { ItemId = addressId };

        var isNew = await _syncStates.FindByIdAsync(addressId, cancellationToken) is null;

        state.OAuthDisabledUtc = _clock.UtcNow;
        state.OAuthDisabledReason = reason;

        if (isNew)
        {
            await _syncStates.CreateAsync(state, cancellationToken);
        }
        else
        {
            await _syncStates.UpdateAsync(state, cancellationToken);
        }

        Forget(addressId);

        _logger.LogError("The OAuth sign-in of email address '{AddressId}' stopped working and its mailbox is no longer read: {Reason}", addressId.SanitizeLogValue(), reason.SanitizeLogValue());

        foreach (var alert in _alerts)
        {
            await alert.SignInDisabledAsync(addressId, reason, cancellationToken);
        }
    }

    private void Forget(string addressId)
    {
        foreach (var resource in Enum.GetValues<EmailOAuthResource>())
        {
            _memoryCache.Remove(CacheKeyPrefix(addressId) + resource);
        }
    }

    private async Task<TokenResponse> PostTokenAsync(IEmailOAuthProvider provider, EmailOAuthConnection connection, EmailOAuthAppCredentials app, Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        form["client_id"] = app.ClientId;

        if (!string.IsNullOrEmpty(app.ClientSecret))
        {
            form["client_secret"] = app.ClientSecret;
        }

        try
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);

            using var request = new HttpRequestMessage(HttpMethod.Post, provider.GetTokenEndpoint(connection.TenantId))
            {
                Content = new FormUrlEncodedContent(form),
            };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            return TokenResponse.Parse(body, response.IsSuccessStatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // The exception never carries the form, so it holds no secret.
            return new TokenResponse { Error = "unreachable" };
        }
    }

    private IEmailOAuthProvider FindProvider(string name)
        => _providers.FirstOrDefault(provider => string.Equals(provider.Name, name, StringComparison.OrdinalIgnoreCase));

    // The cache counts its own time, so the lifetime is relative: the provider gives it in seconds from now.
    private static TimeSpan Lifetime(int expiresIn)
        => TimeSpan.FromSeconds(Math.Max(expiresIn, 120)).Subtract(_expiryMargin);

    private static string CacheKeyPrefix(string addressId)
        => $"EmailOAuth:{addressId}:";

    // The cache key names the provider, the app and the secret too, so a changed sign-in never reads the old token.
    private static string CacheKey(string addressId, EmailOAuthResource resource, EmailOAuthConnection connection)
        => CacheKeyPrefix(addressId) + resource + ":" + connection.Provider + ":" + connection.ConnectionId + ":" + connection.ConnectedUtc?.Ticks;

    private sealed class TokenResponse
    {
        public string AccessToken { get; init; }

        public string RefreshToken { get; init; }

        public int ExpiresIn { get; init; }

        public string Account { get; init; }

        public string Error { get; init; }

        public static TokenResponse Parse(string body, bool succeeded)
        {
            JsonElement root;

            try
            {
                using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                root = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return new TokenResponse { Error = succeeded ? "invalid_response" : "server_error" };
            }

            if (!succeeded || root.TryGetProperty("error", out _))
            {
                // Only the provider's error code is kept: its description can quote what was sent.
                return new TokenResponse { Error = Text(root, "error") ?? "server_error" };
            }

            var accessToken = Text(root, "access_token");

            if (string.IsNullOrEmpty(accessToken))
            {
                return new TokenResponse { Error = "invalid_response" };
            }

            return new TokenResponse
            {
                AccessToken = accessToken,
                RefreshToken = Text(root, "refresh_token"),
                ExpiresIn = root.TryGetProperty("expires_in", out var expires) && expires.TryGetInt32(out var seconds) ? seconds : 3600,
                Account = AccountOf(Text(root, "id_token")),
            };
        }

        private static string Text(JsonElement root, string name)
            => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        // The ID token came straight from the token endpoint over TLS, so its claims are read without checking its
        // signature: only to show which mailbox consented.
        private static string AccountOf(string idToken)
        {
            var parts = idToken?.Split('.');

            if (parts is not { Length: 3 })
            {
                return null;
            }

            try
            {
                using var claims = JsonDocument.Parse(WebEncoders.Base64UrlDecode(parts[1]));

                return Text(claims.RootElement, "email") ?? Text(claims.RootElement, "preferred_username") ?? Text(claims.RootElement, "upn");
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                return null;
            }
        }
    }
}
