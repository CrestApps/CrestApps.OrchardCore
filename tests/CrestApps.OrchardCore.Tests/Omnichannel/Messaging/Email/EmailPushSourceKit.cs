using System.Net;
using System.Text;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using MailKit.Security;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// What the Microsoft Graph and Gmail source tests share: an address signed in with OAuth, the provider's API answered
/// from recorded payloads, and a receiver that records each email it is handed.
/// </summary>
internal sealed class EmailPushSourceKit
{
    // Monday 16 November 2026, noon in New York.
    public static readonly DateTime Noon = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    public EmailPushSourceKit(EmailInboundMode mode, string account)
    {
        Address = new OmnichannelChannelEndpoint { ItemId = "address-push", Value = account, Capabilities = [OmnichannelConstants.Channels.Email] };
        Settings = new EmailAddressSettings
        {
            InboundMode = mode,
            OAuth = new EmailOAuthConnection
            {
                Provider = mode == EmailInboundMode.Gmail ? EmailOAuthProviders.Google : EmailOAuthProviders.Microsoft,
                ConnectionId = "connection-1",
                AddressId = "address-push",
                Account = account,
                SecretName = "Email.OAuth.address-push",
                Status = EmailOAuthStatus.Connected,
                ConnectedUtc = Noon.AddDays(-1),
            },
            Gmail = new EmailGmailSettings { TopicName = "projects/contoso-mail/topics/support-inbox" },
        };
        Address.Put(Settings);

        Tokens
            .Setup(service => service.GetAccessTokenAsync(It.IsAny<OmnichannelChannelEndpoint>(), EmailOAuthResource.MailApi, It.IsAny<CancellationToken>()))
            .ReturnsAsync("access-token-1");

        Receiver
            .Setup(receiver => receiver.ReceiveAsync(It.IsAny<InboundEmail>(), It.IsAny<string>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((InboundEmail email, string source, bool _, CancellationToken _) =>
            {
                if (_failOnce.Remove(email.MessageId))
                {
                    throw new InvalidOperationException("The database is out of reach.");
                }

                Received.Add((email, source));

                return new EmailInboundResult { Status = EmailInboundStatus.Accepted, InboxMessageId = $"inbox-{Received.Count}" };
            });

        Clock.SetupGet(clock => clock.UtcNow).Returns(Noon);

        HttpFactory.Setup(factory => factory.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(Http, disposeHandler: false));
    }

    private readonly HashSet<string> _failOnce = new(StringComparer.Ordinal);

    public OmnichannelChannelEndpoint Address { get; }

    public EmailAddressSettings Settings { get; }

    public Mock<IEmailOAuthTokenService> Tokens { get; } = new();

    public Mock<IEmailInboundReceiver> Receiver { get; } = new();

    public List<(InboundEmail Email, string Source)> Received { get; } = [];

    public Mock<IClock> Clock { get; } = new();

    public RecordedProvider Http { get; } = new();

    public Mock<IHttpClientFactory> HttpFactory { get; } = new();

    public InMemoryCatalog<EmailMailboxSyncState> States { get; } = new();

    public PrefixProtector Protector { get; } = new();

    /// <summary>
    /// Makes the receiver fail the first time it is handed an email.
    /// </summary>
    public void FailOnce(string messageId)
        => _failOnce.Add(messageId);

    public static IEmailPushNotificationUrls Urls(string baseUrl)
    {
        var urls = new Mock<IEmailPushNotificationUrls>();
        urls.Setup(value => value.GetUrlAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string route, bool withKey) => baseUrl is null ? null : $"{baseUrl}/{route}{(withKey ? "?key=site-key" : string.Empty)}");

        return urls.Object;
    }

    public static string Mime(string messageId, string subject)
        => $"""
            From: Ann Lee <ann@example.com>
            To: support@contoso.com
            Subject: {subject}
            Message-ID: <{messageId}>
            Date: Mon, 16 Nov 2026 11:58:00 -0500
            MIME-Version: 1.0
            Content-Type: text/plain; charset=utf-8

            My laptop will not start.
            """.ReplaceLineEndings("\r\n");

    /// <summary>
    /// The provider's API, answering each request from the recorded payload of its URL.
    /// </summary>
    internal sealed class RecordedProvider : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _answers = new(StringComparer.Ordinal);

        public List<(HttpMethod Method, string Url, string Body, string Authorization)> Requests { get; } = [];

        public void Answer(string url, string body, HttpStatusCode status = HttpStatusCode.OK)
            => _answers[url] = (status, body);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.OriginalString;

            Requests.Add((request.Method, url, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken), request.Headers.Authorization?.ToString()));

            return _answers.TryGetValue(url, out var answer)
                ? new HttpResponseMessage(answer.Status) { Content = new StringContent(answer.Body, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"error":{"code":"NotRecorded"}}""") };
        }
    }

    internal sealed class PrefixProtector : IEmailSecretProtector
    {
        public string Protect(string secret)
            => secret is null ? null : "protected:" + secret;

        public string Unprotect(string protectedSecret)
            => protectedSecret?.StartsWith("protected:", StringComparison.Ordinal) == true ? protectedSecret["protected:".Length..] : null;

        public Task<string> ReadAsync(StoredSecret stored)
            => Task.FromResult(Unprotect(stored.ProtectedValue));

        public Task<StoredSecret> ApplyAsync(StoredSecret stored, SecretInputViewModel posted, ModelStateDictionary modelState, string htmlFieldName, bool remove)
            => throw new NotSupportedException();
    }
}
