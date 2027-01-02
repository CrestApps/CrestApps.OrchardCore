using System.Collections.Concurrent;
using System.Net;
using System.Text;
using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors.OAuth;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Tests.Agent.Secrets;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The OAuth mailbox sign-in, against the documented token endpoint contract of the Microsoft identity
/// platform with recorded answers: a refresh token the provider refuses turns the address's sign-in off and tells its
/// administrators once; no token or secret is ever written to the log.
/// </summary>
public sealed class EmailOAuthTokenServiceTests
{
    private const string RefreshToken = "M.R3_BAY.refresh-token-7f3a9c";
    private const string ClientSecret = "app-client-secret-1b2c3d";
    private const string AccessToken = "eyJ0eXAiOiJKV1QiLCJhbGciOi.access-token-99";
    private const string RotatedRefreshToken = "M.R3_BAY.refresh-token-rotated-55";

    // Monday 16 November 2026, noon in New York.
    private static readonly DateTime _noon = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ExpiredRefresh_DisablesAndNotifies()
    {
        // Arrange: the Microsoft identity platform answers an expired refresh token with 400 invalid_grant.
        var kit = new Kit();
        kit.Http.Respond(HttpStatusCode.BadRequest, """
            {"error":"invalid_grant","error_description":"AADSTS700082: The refresh token has expired due to inactivity.","error_codes":[700082]}
            """);

        // Act
        var first = await Assert.ThrowsAsync<EmailOAuthSignInException>(() => kit.Service.GetAccessTokenAsync(kit.Address, EmailOAuthResource.Imap, TestContext.Current.CancellationToken));
        var second = await Assert.ThrowsAsync<EmailOAuthSignInException>(() => kit.Service.GetAccessTokenAsync(kit.Address, EmailOAuthResource.Smtp, TestContext.Current.CancellationToken));

        // Assert: off, told once, and the provider is not asked again.
        Assert.True(first.IsDisabled);
        Assert.True(second.IsDisabled);

        var state = Assert.Single(kit.States.Entries);
        Assert.Equal(_noon, state.OAuthDisabledUtc);
        Assert.Contains("invalid_grant", state.OAuthDisabledReason, StringComparison.Ordinal);

        var alert = Assert.Single(kit.Alerts.Disabled);
        Assert.Equal("address-support", alert.AddressId);
        Assert.Single(kit.Http.Requests);
    }

    [Fact]
    public async Task SecretNeverAppearsInLogs()
    {
        // Arrange: a refusal that quotes the token back, then a sign-in that works and rotates its refresh token.
        var refused = new Kit();
        refused.Http.Respond(HttpStatusCode.BadRequest, $$"""{"error":"invalid_grant","error_description":"Token {{RefreshToken}} was revoked."}""");

        var working = new Kit();
        working.Http.Respond(HttpStatusCode.OK, $$"""{"token_type":"Bearer","access_token":"{{AccessToken}}","refresh_token":"{{RotatedRefreshToken}}","expires_in":3599}""");

        // Act
        var exception = await Assert.ThrowsAsync<EmailOAuthSignInException>(() => refused.Service.GetAccessTokenAsync(refused.Address, EmailOAuthResource.Imap, TestContext.Current.CancellationToken));
        var token = await working.Service.GetAccessTokenAsync(working.Address, EmailOAuthResource.Imap, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AccessToken, token);
        Assert.Equal(RotatedRefreshToken, working.SavedRefreshToken);

        var everything = string.Join('\n', refused.Logs.Messages.Concat(working.Logs.Messages))
            + exception.Message
            + refused.States.Entries.Single().OAuthDisabledReason
            + string.Join('\n', refused.Alerts.Disabled.Select(alert => alert.Reason));

        Assert.NotEmpty(refused.Logs.Messages);
        Assert.DoesNotContain(RefreshToken, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(RotatedRefreshToken, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(ClientSecret, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(AccessToken, everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWorkingRefresh_IsAskedForOnce_ThenServedFromMemory()
    {
        // Arrange
        var kit = new Kit();
        kit.Http.Respond(HttpStatusCode.OK, $$"""{"token_type":"Bearer","access_token":"{{AccessToken}}","expires_in":3599}""");

        // Act
        var first = await kit.Service.GetAccessTokenAsync(kit.Address, EmailOAuthResource.Imap, TestContext.Current.CancellationToken);
        var second = await kit.Service.GetAccessTokenAsync(kit.Address, EmailOAuthResource.Imap, TestContext.Current.CancellationToken);

        // Assert: the refresh grant carries the client and the scope of IMAP only.
        Assert.Equal(AccessToken, first);
        Assert.Equal(AccessToken, second);

        var request = Assert.Single(kit.Http.Requests);
        Assert.Equal("https://login.microsoftonline.com/contoso.onmicrosoft.com/oauth2/v2.0/token", request.Url);
        Assert.Contains("grant_type=refresh_token", request.Body, StringComparison.Ordinal);
        Assert.Contains("client_id=app-1", request.Body, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString(MicrosoftEmailOAuthProvider.ImapScope), request.Body, StringComparison.Ordinal);
        Assert.Empty(kit.Alerts.Disabled);
    }

    [Fact]
    public async Task ASignInWhoseSecretIsGone_IsTurnedOff_WithoutAskingTheProvider()
    {
        // Arrange
        var kit = new Kit();
        kit.RemoveRefreshToken();

        // Act
        var exception = await Assert.ThrowsAsync<EmailOAuthSignInException>(() => kit.Service.GetAccessTokenAsync(kit.Address, EmailOAuthResource.Imap, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(exception.IsDisabled);
        Assert.Single(kit.Alerts.Disabled);
        Assert.Empty(kit.Http.Requests);
    }

    [Fact]
    public async Task AProviderThatIsDown_DoesNotDisableTheSignIn()
    {
        // Arrange
        var kit = new Kit();
        kit.Http.Respond(HttpStatusCode.ServiceUnavailable, """{"error":"temporarily_unavailable"}""");

        // Act
        var exception = await Assert.ThrowsAsync<EmailOAuthSignInException>(() => kit.Service.GetAccessTokenAsync(kit.Address, EmailOAuthResource.MailApi, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(exception.IsDisabled);
        Assert.Empty(kit.States.Entries);
        Assert.Empty(kit.Alerts.Disabled);
    }

    [Fact]
    public async Task TheAuthorizationUrl_AsksForOfflineAccess_WithPkce()
    {
        // Arrange
        var kit = new Kit();

        // Act
        var url = await kit.Service.CreateAuthorizationUrlAsync(kit.Connection, "https://site.example/Admin/omnichannel/email/oauth/callback", "state-1", "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk", TestContext.Current.CancellationToken);

        // Assert: RFC 7636 appendix B's verifier gives its challenge.
        Assert.StartsWith("https://login.microsoftonline.com/contoso.onmicrosoft.com/oauth2/v2.0/authorize?", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", url, StringComparison.Ordinal);
        Assert.Contains("offline_access", Uri.UnescapeDataString(url), StringComparison.Ordinal);
        Assert.DoesNotContain(ClientSecret, url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RedeemingTheCode_KeepsTheRefreshTokenInSecrets_AndRecordsTheMailbox()
    {
        // Arrange: an ID token naming the mailbox (header.payload.signature; only the payload is read).
        var kit = new Kit(connected: false);
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"email":"support@contoso.com"}""")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        kit.Http.Respond(HttpStatusCode.OK, $$"""{"access_token":"{{AccessToken}}","refresh_token":"{{RefreshToken}}","expires_in":3599,"id_token":"e30.{{payload}}.sig"}""");

        // Act
        var result = await kit.Service.RedeemCodeAsync(kit.Address, "code-1", "verifier-1", "https://site.example/callback", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("support@contoso.com", result.Account);
        Assert.Equal(RefreshToken, kit.SavedRefreshToken);

        Assert.True(kit.Address.TryGet<EmailAddressSettings>(out var settings));
        var connection = settings.OAuth;
        Assert.Equal(EmailOAuthStatus.Connected, connection.Status);
        Assert.Equal("address-support", connection.AddressId);
        Assert.Equal(_noon, connection.ConnectedUtc);
        Assert.Contains("code_verifier=verifier-1", Assert.Single(kit.Http.Requests).Body, StringComparison.Ordinal);
    }

    private sealed class Kit
    {
        private const string SecretName = "Email.OAuth.address-support";

        private readonly SecretToolDoubles _secrets = new();

        public Kit(bool connected = true)
        {
            Connection = new EmailOAuthConnection
            {
                Provider = EmailOAuthProviders.Microsoft,
                ConnectionId = "connection-1",
                TenantId = "contoso.onmicrosoft.com",
                AddressId = connected ? "address-support" : null,
                Account = "support@contoso.com",
                SecretName = connected ? SecretName : null,
                Status = connected ? EmailOAuthStatus.Connected : EmailOAuthStatus.NotConnected,
                ConnectedUtc = connected ? _noon.AddDays(-30) : null,
            };

            Address = new OmnichannelChannelEndpoint { ItemId = "address-support", Value = "support@contoso.com" };
            Address.Put(new EmailAddressSettings { OAuth = Connection });

            if (connected)
            {
                _secrets.Database.Add(SecretName, new TextSecret { Text = RefreshToken }, "The sign-in.", expiresUtc: null);
            }

            var services = new ServiceCollection();
            _secrets.AddTo(services);

            var credentials = new Mock<IEmailOAuthAppCredentialsSource>();
            credentials.Setup(source => source.GetAsync("connection-1", It.IsAny<CancellationToken>())).ReturnsAsync(new EmailOAuthAppCredentials("app-1", ClientSecret));

            var clock = new Mock<IClock>();
            clock.SetupGet(value => value.UtcNow).Returns(_noon);

            var factory = new Mock<IHttpClientFactory>();
            factory.Setup(value => value.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(Http, disposeHandler: false));

            var accessTokens = new OAuthAccessTokenCache();

            Service = new EmailOAuthTokenService(
                [new MicrosoftEmailOAuthProvider(), new GoogleEmailOAuthProvider()],
                credentials.Object,
                new OAuthRefreshTokenService(services.BuildServiceProvider().GetRequiredService<ISecretManager>(), new KeyedDistributedLock(), factory.Object, accessTokens, clock.Object),
                States,
                [Alerts],
                factory.Object,
                accessTokens,
                clock.Object,
                Logs);
        }

        public EmailOAuthConnection Connection { get; }

        public OmnichannelChannelEndpoint Address { get; }

        public RecordedHttp Http { get; } = new();

        public InMemoryCatalog<EmailMailboxSyncState> States { get; } = new();

        public RecordingAlerts Alerts { get; } = new();

        public string SavedRefreshToken => (_secrets.Database.Peek(SecretName) as TextSecret)?.Text;

        public RecordingLogger Logs { get; } = new();

        public void RemoveRefreshToken()
            => _secrets.Database.Add(SecretName, new TextSecret(), "The sign-in.", expiresUtc: null);

        public EmailOAuthTokenService Service { get; }
    }

    internal sealed class RecordedHttp : HttpMessageHandler
    {
        private HttpStatusCode _status = HttpStatusCode.OK;
        private string _body = "{}";

        public List<(string Url, string Body)> Requests { get; } = [];

        public void Respond(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));

            return new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") };
        }
    }

    internal sealed class RecordingAlerts : IEmailOAuthAlerts
    {
        public List<(string AddressId, string Reason)> Disabled { get; } = [];

        public Task SignInDisabledAsync(string addressId, string reason, CancellationToken cancellationToken = default)
        {
            Disabled.Add((addressId, reason));

            return Task.CompletedTask;
        }
    }

    internal sealed class RecordingLogger : ILogger<EmailOAuthTokenService>
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => Messages.Enqueue(formatter(state, exception) + (exception is null ? string.Empty : "\n" + exception));
    }
}
