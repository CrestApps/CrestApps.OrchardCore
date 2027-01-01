using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Serialization;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.Core.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// The OAuth2 token service of the AI connections. The client-secret and private-key grants go through the package's
/// <see cref="DefaultOAuth2TokenService"/>, whose named client <see cref="AIEgress.AddAIEgressGuards"/> guards. The
/// package sends the mTLS grant through a bare handler of its own, which reaches any address and follows redirects, so
/// that grant is sent here instead, through the egress guard with the client certificate (review 11, C13).
/// <para>
/// The package caches every token under the endpoint, the client and the scopes only, with no credential, and the memory
/// cache is shared by every tenant. A connection that named the same endpoint, client and scopes with any secret or key
/// would get another connection's token and send it to its own server. So the package's service is given a view of the
/// cache whose every key carries a hash of the secret or the key, and only a request with the same credential reads the
/// token it cached (review 4, Medium 1).
/// </para>
/// </summary>
internal sealed class EgressGuardedOAuth2TokenService : IOAuth2TokenService
{
    // The package's own expiry rules.
    private const int ExpirationBufferSeconds = 60;

    // How long an HttpClient, which sends the other two grants, waits for an answer. The mTLS grant is sent without one, so
    // a token server that stops answering would hold the request, and the chat turn behind it, forever.
    private static readonly TimeSpan _mtlsTimeout = TimeSpan.FromSeconds(100);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOAuth2MtlsHandlerFactory _mtlsHandlerFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultOAuth2TokenService> _innerLogger;
    private readonly IMemoryCache _cache;
    private readonly ILogger _logger;
    private readonly bool _isDevelopment;
    private readonly bool _allowPrivateNetwork;
    private readonly IShellConfiguration _shellConfiguration;

    public EgressGuardedOAuth2TokenService(
        IHttpClientFactory httpClientFactory,
        IOAuth2MtlsHandlerFactory mtlsHandlerFactory,
        TimeProvider timeProvider,
        IMemoryCache cache,
        IOptions<AIEgressOptions> options,
        ILogger<EgressGuardedOAuth2TokenService> logger,
        ILogger<DefaultOAuth2TokenService> innerLogger,
        IHostEnvironment hostEnvironment = null,
        IShellConfiguration shellConfiguration = null)
    {
        _httpClientFactory = httpClientFactory;
        _mtlsHandlerFactory = mtlsHandlerFactory;
        _timeProvider = timeProvider;
        _innerLogger = innerLogger;
        _cache = cache;
        _logger = logger;
        _isDevelopment = hostEnvironment?.IsDevelopment() == true;
        _allowPrivateNetwork = options.Value.AllowPrivateNetwork;
        _shellConfiguration = shellConfiguration;
    }

    public Task<string> AcquireTokenAsync(string tokenEndpoint, string clientId, string clientSecret, string scopes = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientSecret);

        return CreateInner(GetCredentialHash(clientSecret, null))
            .AcquireTokenAsync(tokenEndpoint, clientId, clientSecret, scopes, cancellationToken);
    }

    public Task<string> AcquireTokenWithPrivateKeyJwtAsync(string tokenEndpoint, string clientId, string privateKeyPem, string keyId = null, string scopes = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(privateKeyPem);

        return CreateInner(GetCredentialHash(privateKeyPem, keyId))
            .AcquireTokenWithPrivateKeyJwtAsync(tokenEndpoint, clientId, privateKeyPem, keyId, scopes, cancellationToken);
    }

    public async Task<string> AcquireTokenWithMtlsAsync(string tokenEndpoint, string clientId, byte[] clientCertificateBytes, string certificatePassword = null, string scopes = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(tokenEndpoint);
        ArgumentException.ThrowIfNullOrEmpty(clientId);
        ArgumentNullException.ThrowIfNull(clientCertificateBytes);

        var cacheKey = GetMtlsCacheKey(tokenEndpoint, clientId, scopes, clientCertificateBytes, certificatePassword);

        if (_cache.TryGetValue<string>(cacheKey, out var cached))
        {
            return cached;
        }

        var parameters = new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
        };

        if (!string.IsNullOrWhiteSpace(scopes))
        {
            parameters["scope"] = scopes;
        }

        using var certificate = X509CertificateLoader.LoadPkcs12(clientCertificateBytes, string.IsNullOrEmpty(certificatePassword) ? null : certificatePassword);

        // Every address is checked at connect, and a redirect is followed only as the other guarded clients follow it:
        // a redirect that would resend the form to another origin is not followed, so the certificate and the request
        // reach only the endpoint the connection names.
        var handler = EgressNetwork.CreateHandler(_isDevelopment, _allowPrivateNetwork, allowRedirects: false, EgressNetwork.GetProxy(_shellConfiguration));
        handler.SslOptions.ClientCertificates = [certificate];

        using var client = new HttpMessageInvoker(new CrossOriginRedirectHandler { InnerHandler = handler });
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint)
        {
            Content = new FormUrlEncodedContent(parameters),
        };

        var token = await SendMtlsRequestAsync(client, request, cancellationToken);

        if (string.IsNullOrEmpty(token?.AccessToken))
        {
            throw new InvalidOperationException("OAuth2 token response did not contain an access token.");
        }

        var lifetime = token.ExpiresIn > ExpirationBufferSeconds
            ? TimeSpan.FromSeconds(token.ExpiresIn - ExpirationBufferSeconds)
            : TimeSpan.FromMinutes(5);

        _cache.Set(cacheKey, token.AccessToken, lifetime);

        return token.AccessToken;
    }

    // Sends the request and reads its whole answer within the timeout. Running out of time ends as it does with an
    // HttpClient: a cancelled task whose cause is a TimeoutException, which no caller takes for its own cancellation.
    private async Task<TokenResponse> SendMtlsRequestAsync(HttpMessageInvoker client, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(_mtlsTimeout, _timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            using var response = await client.SendAsync(request, either.Token);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("An OAuth2 mTLS token request failed with status {StatusCode}.", response.StatusCode);

                throw new HttpRequestException($"OAuth2 token request failed with status {response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<TokenResponse>(either.Token);
        }
        catch (OperationCanceledException exception) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError("An OAuth2 mTLS token request got no answer within {Seconds} seconds.", _mtlsTimeout.TotalSeconds);

            var message = $"The OAuth2 token request got no answer within {_mtlsTimeout.TotalSeconds} seconds.";

            throw new TaskCanceledException(message, new TimeoutException(message, exception));
        }
    }

    /// <summary>
    /// The cache key of an mTLS token: the endpoint, the client and the scopes, and a hash of the certificate and its
    /// password. The memory cache is shared by every tenant, and the endpoint and client are often public, so a key
    /// without the credential would hand one connection's token to another that names the same client with any
    /// certificate (review 3).
    /// </summary>
    /// <param name="tokenEndpoint">The token endpoint.</param>
    /// <param name="clientId">The client.</param>
    /// <param name="scopes">The scopes.</param>
    /// <param name="clientCertificateBytes">The client certificate.</param>
    /// <param name="certificatePassword">The certificate's password.</param>
    /// <returns>The key.</returns>
    internal static string GetMtlsCacheKey(string tokenEndpoint, string clientId, string scopes, byte[] clientCertificateBytes, string certificatePassword)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(clientCertificateBytes);
        hash.AppendData([0]);
        hash.AppendData(Encoding.UTF8.GetBytes(certificatePassword ?? string.Empty));

        return $"oauth2_mtls_{tokenEndpoint}_{clientId}_{scopes}_{Convert.ToHexString(hash.GetHashAndReset())}";
    }

    /// <summary>
    /// A hash of a client secret or a private key (and its key id), which every cache key of the package's service carries.
    /// </summary>
    /// <param name="credential">The secret or the private key.</param>
    /// <param name="keyId">The key id, if any.</param>
    /// <returns>The hash, in hexadecimal.</returns>
    internal static string GetCredentialHash(string credential, string keyId)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(credential ?? string.Empty));
        hash.AppendData([0]);
        hash.AppendData(Encoding.UTF8.GetBytes(keyId ?? string.Empty));

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // The package's service, sending through its guarded named client, with a view of the cache bound to the credential.
    private DefaultOAuth2TokenService CreateInner(string credentialHash)
        => new(_httpClientFactory, _mtlsHandlerFactory, new CredentialScopedMemoryCache(_cache, credentialHash), _timeProvider, _innerLogger);

    /// <summary>
    /// A view of the shared memory cache that appends a credential's hash to every key, so the package's service, whose
    /// keys carry no credential, reads and writes only the entries of the credential it was given.
    /// </summary>
    internal sealed class CredentialScopedMemoryCache : IMemoryCache
    {
        private readonly IMemoryCache _inner;
        private readonly string _suffix;

        public CredentialScopedMemoryCache(IMemoryCache inner, string credentialHash)
        {
            ArgumentNullException.ThrowIfNull(inner);
            ArgumentException.ThrowIfNullOrEmpty(credentialHash);

            _inner = inner;
            _suffix = "_cred_" + credentialHash;
        }

        public ICacheEntry CreateEntry(object key)
            => _inner.CreateEntry(Scope(key));

        public void Remove(object key)
            => _inner.Remove(Scope(key));

        public bool TryGetValue(object key, out object value)
            => _inner.TryGetValue(Scope(key), out value);

        // A view never disposes the cache it reads.
        public void Dispose()
        {
        }

        private string Scope(object key)
            => Convert.ToString(key, CultureInfo.InvariantCulture) + _suffix;
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; }

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }
    }
}
