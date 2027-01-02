using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.OAuth;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// The default <see cref="IEmailOAuthTokenService"/>. Refresh tokens are kept in Orchard Core Secrets, and used, replaced
/// and turned into access tokens by <see cref="OAuthRefreshTokenService"/>, one request at a time. A provider that answers
/// <c>invalid_grant</c> (consent revoked, the password changed, the token expired) turns the address's sign-in off on its
/// mailbox state and tells its administrators, and every later request is refused without asking the provider again, until
/// someone signs in again.
/// Nothing this service logs or throws holds a token or a secret.
/// </summary>
public sealed class EmailOAuthTokenService : IEmailOAuthTokenService
{
    /// <summary>
    /// The name of the HTTP client the token endpoints are called with.
    /// </summary>
    public const string HttpClientName = "CrestApps.Email.OAuth";

    private readonly IEnumerable<IEmailOAuthProvider> _providers;
    private readonly IEmailOAuthAppCredentialsSource _credentials;
    private readonly OAuthRefreshTokenService _refreshTokens;
    private readonly ICatalog<EmailMailboxSyncState> _syncStates;
    private readonly IEnumerable<IEmailOAuthAlerts> _alerts;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly OAuthAccessTokenCache _accessTokens;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthTokenService"/> class.
    /// </summary>
    /// <param name="providers">The OAuth providers.</param>
    /// <param name="credentials">The source of the app registrations' client ids and secrets.</param>
    /// <param name="refreshTokens">Keeps the refresh tokens and gets access tokens with them.</param>
    /// <param name="syncStates">The mailbox states, where a sign-in that stopped working is recorded.</param>
    /// <param name="alerts">Who is told when a sign-in stops working.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="accessTokens">The tenant's in-memory cache of access tokens.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public EmailOAuthTokenService(
        IEnumerable<IEmailOAuthProvider> providers,
        IEmailOAuthAppCredentialsSource credentials,
        OAuthRefreshTokenService refreshTokens,
        ICatalog<EmailMailboxSyncState> syncStates,
        IEnumerable<IEmailOAuthAlerts> alerts,
        IHttpClientFactory httpClientFactory,
        OAuthAccessTokenCache accessTokens,
        IClock clock,
        ILogger<EmailOAuthTokenService> logger)
    {
        _providers = providers;
        _credentials = credentials;
        _refreshTokens = refreshTokens;
        _syncStates = syncStates;
        _alerts = alerts;
        _httpClientFactory = httpClientFactory;
        _accessTokens = accessTokens;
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

        var response = await OAuthTokenClient.RequestAsync(_httpClientFactory.CreateClient(HttpClientName), EndpointOf(provider, connection, app), new Dictionary<string, string>(StringComparer.Ordinal)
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

        await _refreshTokens.SaveRefreshTokenAsync(secretName, response.RefreshToken, $"OAuth sign-in of the email address {address.Value}. Kept by the site; do not edit.");

        connection.SecretName = secretName;
        connection.AddressId = address.ItemId;
        connection.Account = AccountOf(response.IdToken) ?? connection.Account;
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

        // The token of the consent is for the provider's first resource; the others are asked for when needed.
        _accessTokens.Set(CacheKey(address.ItemId, EmailOAuthResource.MailApi, connection), response.AccessToken, _clock.UtcNow.Add(OAuthRefreshTokenService.LifetimeOf(response)));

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

        if (_accessTokens.Get(key, _clock.UtcNow) is { Length: > 0 } cached)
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

        var result = await _refreshTokens.GetAccessTokenAsync(new OAuthRefreshTokenRequest
        {
            CacheKey = key,
            SecretName = connection.SecretName,
            SecretDescription = $"OAuth sign-in of the email address {connection.Account}. Kept by the site; do not edit.",
            HttpClientName = HttpClientName,
            Endpoint = EndpointOf(provider, connection, app),
            Scope = provider.GetScopes(resource),
        }, cancellationToken);

        if (result.AccessToken is not null)
        {
            return result.AccessToken;
        }

        if (result.Failure == OAuthAccessTokenFailure.NoRefreshToken)
        {
            await DisableAsync(addressId, state, "The refresh token is missing from the site's secrets.", cancellationToken);

            throw new EmailOAuthSignInException("The address's refresh token is missing; sign in again.") { IsDisabled = true };
        }

        // invalid_grant is final: the consent was revoked, the password changed or the token expired. Anything else (the
        // provider down, a timeout) may pass, so the next attempt asks again.
        if (result.Error is "invalid_grant" or "unauthorized_client")
        {
            await DisableAsync(addressId, state, $"The provider refused the refresh token ({result.Error}).", cancellationToken);

            throw new EmailOAuthSignInException("The address's OAuth sign-in stopped working; sign in again.") { IsDisabled = true };
        }

        var error = result.Error ?? "busy";

        _logger.LogWarning("Refreshing the OAuth sign-in of email address '{AddressId}' failed: {Error}.", addressId.SanitizeLogValue(), error.SanitizeLogValue());

        throw new EmailOAuthSignInException($"The provider could not give an access token ({error}).");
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
        => SecretTokens.Create(48);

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
        => _accessTokens.RemoveByPrefix(CacheKeyPrefix(addressId));

    private static OAuthTokenEndpoint EndpointOf(IEmailOAuthProvider provider, EmailOAuthConnection connection, EmailOAuthAppCredentials app)
        => new()
        {
            Url = provider.GetTokenEndpoint(connection.TenantId),
            ClientId = app.ClientId,
            ClientSecret = app.ClientSecret,
            ClientAuthentication = OAuthClientAuthentication.RequestBody,
        };

    private IEmailOAuthProvider FindProvider(string name)
        => _providers.FirstOrDefault(provider => string.Equals(provider.Name, name, StringComparison.OrdinalIgnoreCase));

    private static string CacheKeyPrefix(string addressId)
        => $"EmailOAuth:{addressId}:";

    // The cache key names the provider, the app and the secret too, so a changed sign-in never reads the old token.
    private static string CacheKey(string addressId, EmailOAuthResource resource, EmailOAuthConnection connection)
        => CacheKeyPrefix(addressId) + resource + ":" + connection.Provider + ":" + connection.ConnectionId + ":" + connection.ConnectedUtc?.Ticks;

    // The ID token came straight from the token endpoint over TLS, so its claims are read without checking its signature:
    // only to show which mailbox consented.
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

    private static string Text(JsonElement root, string name)
        => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
