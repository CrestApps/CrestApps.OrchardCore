using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// Gets access tokens from refresh tokens kept in Orchard Core secrets, for every module that signs in to another system
/// once and stays signed in. Most providers replace the refresh token each time it is used, and some revoke the whole
/// sign-in when the old one is used again. So one request at a time uses a refresh token, on every server: it reads the
/// token under a lock, and keeps the new one before it lets the lock go. What a refusal means is the caller's to say.
/// </summary>
public sealed class OAuthRefreshTokenService
{
    private static readonly TimeSpan _expiryMargin = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _shortestLifetime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);

    // Longer than the slowest answer of a token endpoint, so the lock never ends while its answer is on the way.
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly ISecretManager _secretManager;
    private readonly IDistributedLock _distributedLock;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly OAuthAccessTokenCache _accessTokens;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="OAuthRefreshTokenService"/> class.
    /// </summary>
    /// <param name="secretManager">Orchard Core Secrets.</param>
    /// <param name="distributedLock">The distributed lock.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="accessTokens">The tenant's access tokens.</param>
    /// <param name="clock">The clock.</param>
    public OAuthRefreshTokenService(
        ISecretManager secretManager,
        IDistributedLock distributedLock,
        IHttpClientFactory httpClientFactory,
        OAuthAccessTokenCache accessTokens,
        IClock clock)
    {
        _secretManager = secretManager;
        _distributedLock = distributedLock;
        _httpClientFactory = httpClientFactory;
        _accessTokens = accessTokens;
        _clock = clock;
    }

    /// <summary>
    /// Returns the cached access token, or gets one with the refresh token and keeps the refresh token the provider gives
    /// in its place.
    /// </summary>
    /// <param name="request">What to ask for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. A refresh that was sent is finished.</param>
    /// <returns>The access token, or why there is none.</returns>
    public async Task<OAuthAccessTokenResult> GetAccessTokenAsync(OAuthRefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.CacheKey);

        if (_accessTokens.Get(request.CacheKey, _clock.UtcNow) is { } cached)
        {
            return new OAuthAccessTokenResult { AccessToken = cached };
        }

        if (string.IsNullOrWhiteSpace(request.SecretName))
        {
            return new OAuthAccessTokenResult { Failure = OAuthAccessTokenFailure.NoRefreshToken };
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockName(request.SecretName), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new OAuthAccessTokenResult { Failure = OAuthAccessTokenFailure.Busy, IsTransient = true };
        }

        await using (locker)
        {
            // Another request may have got one while this one waited for the lock.
            if (_accessTokens.Get(request.CacheKey, _clock.UtcNow) is { } fresh)
            {
                return new OAuthAccessTokenResult { AccessToken = fresh };
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Read only now: the token read before the lock may have been replaced by the request that held it.
            return await RefreshAsync(request);
        }
    }

    /// <summary>
    /// Keeps the refresh token of a new sign-in, after a refresh with the old one is over, so that one can't put its own
    /// token back.
    /// </summary>
    /// <param name="secretName">The name of the text secret.</param>
    /// <param name="refreshToken">The refresh token.</param>
    /// <param name="description">What the secret is, shown in the list of secrets.</param>
    /// <returns>A task.</returns>
    public async Task SaveRefreshTokenAsync(string secretName, string refreshToken, string description)
    {
        ArgumentException.ThrowIfNullOrEmpty(secretName);
        ArgumentException.ThrowIfNullOrEmpty(refreshToken);

        // Kept even when the lock is not given in time: a person has just signed in, and this token exists nowhere else.
        var (locker, _) = await _distributedLock.TryAcquireLockAsync(LockName(secretName), _lockTimeout, _lockExpiration);

        await using (locker)
        {
            await SaveAsync(secretName, refreshToken, description);
        }
    }

    private async Task<OAuthAccessTokenResult> RefreshAsync(OAuthRefreshTokenRequest request)
    {
        var refreshToken = (await _secretManager.GetSecretAsync<TextSecret>(request.SecretName))?.Text?.Trim();

        if (string.IsNullOrEmpty(refreshToken))
        {
            return new OAuthAccessTokenResult { Failure = OAuthAccessTokenFailure.NoRefreshToken };
        }

        var grant = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
        };

        if (!string.IsNullOrEmpty(request.Scope))
        {
            grant["scope"] = request.Scope;
        }

        // Not canceled with the caller: once it is sent, the provider may have replaced the refresh token, and the answer
        // is the only place the new one is.
        var response = await OAuthTokenClient.RequestAsync(_httpClientFactory.CreateClient(request.HttpClientName), request.Endpoint, grant, CancellationToken.None);

        if (response.Error is not null)
        {
            return new OAuthAccessTokenResult
            {
                Failure = response.Error == OAuthTokenErrors.Unreachable ? OAuthAccessTokenFailure.Unreachable : OAuthAccessTokenFailure.Refused,
                Error = response.Error,
                IsTransient = response.IsTransient,
            };
        }

        if (response.RefreshToken is not null && !string.Equals(response.RefreshToken, refreshToken, StringComparison.Ordinal))
        {
            await SaveAsync(request.SecretName, response.RefreshToken, request.SecretDescription);
        }

        _accessTokens.Set(request.CacheKey, response.AccessToken, _clock.UtcNow.Add(LifetimeOf(response)));

        return new OAuthAccessTokenResult { AccessToken = response.AccessToken };
    }

    /// <summary>
    /// Returns how long an access token is handed out: until a minute before it expires.
    /// </summary>
    /// <param name="response">The answer that holds the token.</param>
    /// <returns>The time.</returns>
    public static TimeSpan LifetimeOf(OAuthTokenResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var lifetime = TimeSpan.FromSeconds(response.ExpiresIn) - _expiryMargin;

        return lifetime < _shortestLifetime ? _shortestLifetime : lifetime;
    }

    private Task SaveAsync(string secretName, string refreshToken, string description)
        => _secretManager.SaveSecretAsync(secretName, new TextSecret { Text = refreshToken }, new SecretSaveOptions { Description = description });

    // Every token of a sign-in comes from one refresh token, so the lock is the secret's, not the access token's.
    private static string LockName(string secretName)
        => $"OAuthRefreshToken:{secretName}";
}
