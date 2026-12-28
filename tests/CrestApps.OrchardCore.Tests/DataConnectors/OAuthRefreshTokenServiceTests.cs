using System.Net;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.OAuth;
using CrestApps.OrchardCore.Tests.Agent.Secrets;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.DataConnectors;

/// <summary>
/// The refresh tokens every module that stays signed in to another system shares. The provider of these tests replaces
/// the refresh token each time it is used and refuses the old one for good, as Xero does: requests at the same time, on
/// two servers, must never send a used one.
/// </summary>
public sealed class OAuthRefreshTokenServiceTests
{
    private const string SecretName = "Example.RefreshToken";

    [Fact]
    public async Task TwoServersRefreshingAtOnce_NeverUseARefreshTokenTwice()
    {
        // Arrange: each server has its own memory; the secrets and the lock are shared.
        var kit = new Kit();
        var servers = new[] { kit.CreateServer(), kit.CreateServer() };

        // Act: every request asks for another resource, so none is answered from memory.
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(index => Task.Run(() =>
            servers[index % 2].GetAccessTokenAsync(Request($"key-{index}"), TestContext.Current.CancellationToken))));

        // Assert
        Assert.All(results, result => Assert.Equal(OAuthAccessTokenFailure.None, result.Failure));
        Assert.Equal(0, kit.Refusals);
        Assert.Equal(10, kit.Handler.Requests.Count);
        Assert.Equal("RT-10", kit.RefreshToken);
    }

    [Fact]
    public async Task RequestsForTheSameToken_AskTheProviderOnce()
    {
        // Arrange
        var kit = new Kit();
        var server = kit.CreateServer();

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() =>
            server.GetAccessTokenAsync(Request("same"), TestContext.Current.CancellationToken))));

        // Assert
        Assert.All(results, result => Assert.Equal("AT-1", result.AccessToken));
        Assert.Single(kit.Handler.Requests);
    }

    [Fact]
    public async Task ACallerThatGivesUp_DoesNotLoseTheNewRefreshToken()
    {
        // Arrange: the caller is canceled while the provider answers.
        using var cancellation = new CancellationTokenSource();
        var kit = new Kit { OnRequest = cancellation.Cancel };

        // Act
        var result = await kit.CreateServer().GetAccessTokenAsync(Request("canceled"), cancellation.Token);

        // Assert
        Assert.Equal("AT-1", result.AccessToken);
        Assert.Equal("RT-1", kit.RefreshToken);
    }

    [Fact]
    public async Task ARefusal_GivesTheProvidersCodeOnly_AndKeepsTheRefreshToken()
    {
        // Arrange
        var kit = new Kit { Answer = () => StubHttpHandler.Json("""{"error":"invalid_grant","error_description":"Token RT-0 was revoked."}""", HttpStatusCode.BadRequest) };

        // Act
        var result = await kit.CreateServer().GetAccessTokenAsync(Request("refused"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(result.AccessToken);
        Assert.Equal(OAuthAccessTokenFailure.Refused, result.Failure);
        Assert.Equal("invalid_grant", result.Error);
        Assert.False(result.IsTransient);
        Assert.Equal("RT-0", kit.RefreshToken);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task ABusyProvider_IsWorthAskingAgain(HttpStatusCode status)
    {
        // Arrange: a proxy's page, not JSON.
        var kit = new Kit { Answer = () => new HttpResponseMessage(status) { Content = new StringContent("<html>Busy</html>") } };

        // Act
        var result = await kit.CreateServer().GetAccessTokenAsync(Request("busy"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(OAuthAccessTokenFailure.Refused, result.Failure);
        Assert.Equal(((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture), result.Error);
        Assert.True(result.IsTransient);
    }

    [Fact]
    public async Task AProviderThatCannotBeReached_IsWorthAskingAgain()
    {
        // Arrange
        var kit = new Kit { Answer = () => throw new HttpRequestException("No such host is known.") };

        // Act
        var result = await kit.CreateServer().GetAccessTokenAsync(Request("down"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(OAuthAccessTokenFailure.Unreachable, result.Failure);
        Assert.True(result.IsTransient);
    }

    [Fact]
    public async Task ASecretWithoutARefreshToken_IsNotSentAnywhere()
    {
        // Arrange
        var kit = new Kit();

        // Act
        var missing = await kit.CreateServer().GetAccessTokenAsync(Request("missing", secretName: "Example.Other"), TestContext.Current.CancellationToken);
        var unnamed = await kit.CreateServer().GetAccessTokenAsync(Request("unnamed", secretName: null), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(OAuthAccessTokenFailure.NoRefreshToken, missing.Failure);
        Assert.Equal(OAuthAccessTokenFailure.NoRefreshToken, unnamed.Failure);
        Assert.Empty(kit.Handler.Requests);
    }

    [Fact]
    public async Task ATokenEndpointWithoutHttps_IsNotCalled()
    {
        // Arrange
        var kit = new Kit();

        // Act
        var result = await kit.CreateServer().GetAccessTokenAsync(Request("insecure", url: "http://id.example.com/token"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(OAuthTokenErrors.InsecureEndpoint, result.Error);
        Assert.Empty(kit.Handler.Requests);
    }

    [Fact]
    public async Task TheClientSecret_GoesInTheHeaderOrInTheBody_AsTheProviderWants()
    {
        // Arrange
        var kit = new Kit();
        var server = kit.CreateServer();

        // Act
        await server.GetAccessTokenAsync(Request("header"), TestContext.Current.CancellationToken);
        await server.GetAccessTokenAsync(Request("body", authentication: OAuthClientAuthentication.RequestBody, scope: "mail"), TestContext.Current.CancellationToken);

        // Assert: in the header the secret is form-encoded first (RFC 6749, 2.3.1).
        var header = kit.Handler.Requests[0];
        Assert.Equal("Basic " + Convert.ToBase64String("app:s%2Bcret"u8), header.Authorization);
        Assert.DoesNotContain("client_secret", header.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("scope", header.Body, StringComparison.Ordinal);

        var body = kit.Handler.Requests[1];
        Assert.Null(body.Authorization);
        Assert.Contains("client_id=app", body.Body, StringComparison.Ordinal);
        Assert.Contains("client_secret=s%2Bcret", body.Body, StringComparison.Ordinal);
        Assert.Contains("scope=mail", body.Body, StringComparison.Ordinal);
    }

    private static OAuthRefreshTokenRequest Request(
        string cacheKey,
        string secretName = SecretName,
        string url = "https://id.example.com/token",
        OAuthClientAuthentication authentication = OAuthClientAuthentication.BasicHeader,
        string scope = null)
        => new()
        {
            CacheKey = cacheKey,
            SecretName = secretName,
            SecretDescription = "The refresh token.",
            HttpClientName = "Example",
            Scope = scope,
            Endpoint = new OAuthTokenEndpoint { Url = url, ClientId = "app", ClientSecret = "s+cret", ClientAuthentication = authentication },
        };

    private sealed class Kit
    {
        private readonly SecretToolDoubles _secrets = new();
        private readonly KeyedDistributedLock _locks = new();
        private readonly ISecretManager _secretManager;
        private readonly Lock _provider = new();
        private string _current = "RT-0";
        private int _issued;

        public Kit()
        {
            Handler = new StubHttpHandler(Respond);

            var services = new ServiceCollection();
            _secrets.AddTo(services);
            _secrets.Database.Add(SecretName, new TextSecret { Text = _current }, "The refresh token.", expiresUtc: null);
            _secretManager = services.BuildServiceProvider().GetRequiredService<ISecretManager>();
        }

        public StubHttpHandler Handler { get; }

        public Func<HttpResponseMessage> Answer { get; init; }

        public Action OnRequest { get; init; }

        public int Refusals { get; private set; }

        public string RefreshToken => (_secrets.Database.Peek(SecretName) as TextSecret)?.Text;

        public OAuthRefreshTokenService CreateServer()
            => new(_secretManager, _locks, new StubHttpClientFactory(Handler), new OAuthAccessTokenCache(), new FixedClock());

        private HttpResponseMessage Respond(HttpRequestMessage request, string body)
        {
            OnRequest?.Invoke();

            if (Answer is not null)
            {
                return Answer();
            }

            var sent = QueryHelpers.ParseQuery(body)["refresh_token"].ToString();

            lock (_provider)
            {
                if (sent != _current)
                {
                    Refusals++;

                    return StubHttpHandler.Json("""{"error":"invalid_grant"}""", HttpStatusCode.BadRequest);
                }

                _current = $"RT-{++_issued}";

                return StubHttpHandler.Json($$"""{"access_token":"AT-{{_issued}}","refresh_token":"{{_current}}","expires_in":3600}""");
            }
        }
    }
}
