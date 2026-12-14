using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.Core.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync.Core.Providers;

/// <summary>
/// What an accounting package's API is reached with: read from the accounting settings and the Data Connection they
/// name. The connection holds the API address, the token address and the OAuth client id, and keeps the client secret
/// encrypted; the refresh token is a text secret, because the package replaces it as it is used.
/// </summary>
/// <param name="ConnectionId">The id of the Data Connection.</param>
/// <param name="BaseUrl">The address of the API, without a trailing slash.</param>
/// <param name="TokenUrl">The address of the OAuth token endpoint.</param>
/// <param name="ClientId">The OAuth client id.</param>
/// <param name="ClientSecret">The OAuth client secret.</param>
/// <param name="CompanyId">The company (QuickBooks Online realm, Xero tenant) the site's books are in.</param>
/// <param name="RefreshTokenSecretName">The name of the text secret that holds the refresh token.</param>
public sealed record AccountingApiConnection(
    string ConnectionId,
    string BaseUrl,
    string TokenUrl,
    string ClientId,
    string ClientSecret,
    string CompanyId,
    string RefreshTokenSecretName);

/// <summary>
/// The answer of an accounting package's API: the parsed body when it succeeded, else why it failed and whether trying
/// again later may work.
/// </summary>
public sealed class AccountingApiResponse
{
    /// <summary>
    /// Gets whether the call succeeded.
    /// </summary>
    public bool Succeeded { get; init; }

    /// <summary>
    /// Gets the HTTP status code, or 0 when the package was not reached.
    /// </summary>
    public HttpStatusCode StatusCode { get; init; }

    /// <summary>
    /// Gets the parsed body, when there is one.
    /// </summary>
    public JsonNode Body { get; init; }

    /// <summary>
    /// Gets why the call failed.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets whether trying again later may work: the package was down, slow or busy.
    /// </summary>
    public bool CanRetry { get; init; }
}

/// <summary>
/// The tenant's in-memory cache of the accounting packages' access tokens. An access token lives an hour or less; it is
/// never stored.
/// </summary>
public sealed class AccountingAccessTokenCache
{
    private readonly ConcurrentDictionary<string, (string Token, DateTime ExpiresUtc)> _tokens = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets a token that has not expired.
    /// </summary>
    public string Get(string key, DateTime nowUtc)
        => _tokens.TryGetValue(key, out var entry) && entry.ExpiresUtc > nowUtc ? entry.Token : null;

    /// <summary>
    /// Keeps a token until shortly before it expires.
    /// </summary>
    public void Set(string key, string token, DateTime expiresUtc)
        => _tokens[key] = (token, expiresUtc);

    /// <summary>
    /// Forgets a token the package refused.
    /// </summary>
    public void Remove(string key)
        => _tokens.TryRemove(key, out _);
}

/// <summary>
/// Calls an accounting package's API with an OAuth 2.0 access token got from the refresh token, through an egress
/// guarded HTTP client. A refresh is done under a lock, because the packages replace the refresh token as it is used and
/// a second refresh with the old one would fail; the new refresh token is saved to its secret at once. A call refused for
/// its token is made once more with a new one. Nothing is retried here otherwise: the sync's queue retries with back-off,
/// and every write carries an idempotency key.
/// </summary>
public sealed class AccountingApiClient
{
    private static readonly TimeSpan _expiryMargin = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly IServiceProvider _services;
    private readonly ISiteService _siteService;
    private readonly ISecretManager _secretManager;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IDistributedLock _distributedLock;
    private readonly AccountingAccessTokenCache _accessTokens;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingApiClient"/> class.
    /// </summary>
    public AccountingApiClient(
        IServiceProvider services,
        ISiteService siteService,
        ISecretManager secretManager,
        IHttpClientFactory httpClientFactory,
        IDistributedLock distributedLock,
        AccountingAccessTokenCache accessTokens,
        IClock clock,
        ILogger<AccountingApiClient> logger)
    {
        _services = services;
        _siteService = siteService;
        _secretManager = secretManager;
        _httpClientFactory = httpClientFactory;
        _distributedLock = distributedLock;
        _accessTokens = accessTokens;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Reads the connection of the accounting settings, or says what is missing.
    /// </summary>
    /// <param name="defaultBaseUrl">The package's API address, used when the connection names none.</param>
    /// <param name="defaultTokenUrl">The package's token address, used when the connection names none.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<(AccountingApiConnection Connection, string Error)> GetConnectionAsync(string defaultBaseUrl, string defaultTokenUrl, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (string.IsNullOrWhiteSpace(settings.ConnectionId))
        {
            return (null, "Choose the Data Connection of the accounting package in the accounting settings.");
        }

        if (string.IsNullOrWhiteSpace(settings.CompanyId))
        {
            return (null, "Enter the company id of the accounting package in the accounting settings.");
        }

        if (string.IsNullOrWhiteSpace(settings.RefreshTokenSecretName))
        {
            return (null, "Choose the secret that holds the refresh token in the accounting settings.");
        }

        if (_services.GetService<IDataConnectionResolver>() is not { } resolver)
        {
            return (null, "Enable the Data Connectors feature: the accounting package's credentials are a Data Connection.");
        }

        var context = await resolver.ResolveAsync(settings.ConnectionId, cancellationToken);

        if (context is null)
        {
            return (null, "The Data Connection of the accounting settings no longer exists.");
        }

        var http = context.Connection.GetOrCreate<HttpConnectionSettings>();
        var clientId = http.Authentication?.ClientId;
        var clientSecret = context.Secrets.Get(HttpAuthenticationSecrets.ClientSecret);

        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrEmpty(clientSecret))
        {
            return (null, "Enter the OAuth client id and secret of the accounting package in its Data Connection.");
        }

        var baseUrl = string.IsNullOrWhiteSpace(http.BaseUrl) ? defaultBaseUrl : http.BaseUrl.Trim();
        var tokenUrl = string.IsNullOrWhiteSpace(http.Authentication.TokenUrl) ? defaultTokenUrl : http.Authentication.TokenUrl.Trim();

        return (new AccountingApiConnection(
            settings.ConnectionId,
            baseUrl.TrimEnd('/'),
            tokenUrl,
            clientId.Trim(),
            clientSecret,
            settings.CompanyId.Trim(),
            settings.RefreshTokenSecretName), null);
    }

    /// <summary>
    /// Sends a request with an access token, and once more with a new token when the package refuses the token.
    /// </summary>
    /// <param name="httpClientName">The name of the egress guarded client of the package.</param>
    /// <param name="connection">The connection.</param>
    /// <param name="createRequest">Makes the request; it is called again for the second try.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<AccountingApiResponse> SendAsync(string httpClientName, AccountingApiConnection connection, Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(createRequest);

        var client = _httpClientFactory.CreateClient(httpClientName);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var (token, tokenError, canRetryToken) = await GetAccessTokenAsync(client, connection, cancellationToken);

            if (token is null)
            {
                return new AccountingApiResponse { Error = tokenError, CanRetry = canRetryToken };
            }

            using var request = createRequest();

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            HttpResponseMessage response;

            try
            {
                response = await client.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                return new AccountingApiResponse { Error = $"The accounting package could not be reached: {ex.Message}", CanRetry = true };
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new AccountingApiResponse { Error = "The accounting package did not answer in time.", CanRetry = true };
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                {
                    // The token expired early or was revoked: get a new one and try once more.
                    _accessTokens.Remove(CacheKey(connection));

                    continue;
                }

                var text = await response.Content.ReadAsStringAsync(cancellationToken);
                var body = Parse(text);

                if (response.IsSuccessStatusCode)
                {
                    return new AccountingApiResponse { Succeeded = true, StatusCode = response.StatusCode, Body = body };
                }

                var status = (int)response.StatusCode;

                return new AccountingApiResponse
                {
                    StatusCode = response.StatusCode,
                    Body = body,
                    Error = $"The accounting package refused the call ({status}).",
                    CanRetry = status is 408 or 409 or 423 or 429 || status >= 500,
                };
            }
        }

        return new AccountingApiResponse { StatusCode = HttpStatusCode.Unauthorized, Error = "The accounting package refused the access token.", CanRetry = true };
    }

    /// <summary>
    /// Parses a JSON body, or returns <see langword="null"/> when it is empty or not JSON.
    /// </summary>
    /// <param name="text">The body.</param>
    public static JsonNode Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<(string Token, string Error, bool CanRetry)> GetAccessTokenAsync(HttpClient client, AccountingApiConnection connection, CancellationToken cancellationToken)
    {
        var key = CacheKey(connection);

        if (_accessTokens.Get(key, _clock.UtcNow) is { Length: > 0 } cached)
        {
            return (cached, null, false);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"AccountingSync:OAuth:{connection.ConnectionId}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return (null, "Another request is getting an access token from the accounting package.", true);
        }

        await using (locker)
        {
            // Another request may have got one while this one waited for the lock.
            if (_accessTokens.Get(key, _clock.UtcNow) is { Length: > 0 } fresh)
            {
                return (fresh, null, false);
            }

            var refreshToken = (await _secretManager.GetSecretAsync<TextSecret>(connection.RefreshTokenSecretName))?.Text;

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return (null, $"The secret '{connection.RefreshTokenSecretName}' holds no refresh token: connect the accounting package again.", false);
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, connection.TokenUrl)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = refreshToken.Trim(),
                }),
            };

            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{connection.ClientId}:{connection.ClientSecret}")));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            HttpResponseMessage response;

            try
            {
                response = await client.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                return (null, $"The accounting package's sign-in could not be reached: {ex.Message}", true);
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (null, "The accounting package's sign-in did not answer in time.", true);
            }

            using (response)
            {
                var body = Parse(await response.Content.ReadAsStringAsync(cancellationToken));

                if (!response.IsSuccessStatusCode)
                {
                    var error = body?["error"]?.GetValue<string>() ?? ((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture);

                    // invalid_grant is final: the refresh token expired or the connection was revoked.
                    if (string.Equals(error, "invalid_grant", StringComparison.Ordinal) || string.Equals(error, "invalid_client", StringComparison.Ordinal) || string.Equals(error, "unauthorized_client", StringComparison.Ordinal))
                    {
                        _logger.LogWarning("The accounting package refused the refresh token of connection {ConnectionId}: {Error}.", connection.ConnectionId.SanitizeLogValue(), error.SanitizeLogValue());

                        return (null, $"The accounting package refused the refresh token ({error}): connect the accounting package again.", false);
                    }

                    return (null, $"The accounting package could not give an access token ({error}).", (int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests);
                }

                var accessToken = body?["access_token"]?.GetValue<string>();

                if (string.IsNullOrEmpty(accessToken))
                {
                    return (null, "The accounting package answered without an access token.", true);
                }

                var newRefreshToken = body["refresh_token"]?.GetValue<string>();

                // The packages replace the refresh token as it is used; the old one stops working soon after.
                if (!string.IsNullOrEmpty(newRefreshToken) && !string.Equals(newRefreshToken, refreshToken.Trim(), StringComparison.Ordinal))
                {
                    await _secretManager.SaveSecretAsync(
                        connection.RefreshTokenSecretName,
                        new TextSecret { Text = newRefreshToken },
                        new SecretSaveOptions { Description = "The refresh token of the accounting package. Kept by the accounting sync; do not edit." });
                }

                var lifetime = body["expires_in"] is JsonValue expires && expires.TryGetValue<int>(out var seconds) && seconds > 0 ? TimeSpan.FromSeconds(seconds) : TimeSpan.FromMinutes(30);

                if (lifetime > _expiryMargin * 2)
                {
                    lifetime -= _expiryMargin;
                }

                _accessTokens.Set(key, accessToken, _clock.UtcNow.Add(lifetime));

                return (accessToken, null, false);
            }
        }
    }

    private static string CacheKey(AccountingApiConnection connection)
        => $"{connection.ConnectionId}:{connection.CompanyId}";
}

/// <summary>
/// Registers what an accounting package's provider calls its API with.
/// </summary>
public static class AccountingApiClientServiceCollectionExtensions
{
    /// <summary>
    /// Registers the API client, the access token cache and the package's egress guarded HTTP client. No resilience
    /// handler is added: a failed call is retried by the sync's queue, with back-off, and every write carries an
    /// idempotency key.
    /// </summary>
    /// <param name="services">The tenant service collection.</param>
    /// <param name="httpClientName">The name of the package's HTTP client.</param>
    public static IServiceCollection AddAccountingApiClient(this IServiceCollection services, string httpClientName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(httpClientName);

        services.TryAddSingleton<AccountingAccessTokenCache>();
        services.TryAddScoped<AccountingApiClient>();
        services.AddEgressGuardedHttpClient(httpClientName, client => client.Timeout = TimeSpan.FromSeconds(60));

        return services;
    }
}
