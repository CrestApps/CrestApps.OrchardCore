using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.DeliveryEvents;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The sender throttle of the inbound receiver (WP05-T01): a sender above the address's limit in its window is held back
/// in the quarantine with its cause, before anything is stored, and a released email is received without the throttle.
/// </summary>
public sealed class InboundSenderThrottleTests
{
    // Monday 16 November 2026, noon in New York.
    private static readonly DateTime _noon = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task OverThreshold_Quarantined()
    {
        // Arrange: three emails in 15 minutes allowed; the fourth is one too many.
        var kit = new Kit(maxMessages: 3, windowMinutes: 15);

        // Act
        var results = new List<EmailInboundResult>();

        for (var i = 0; i < 4; i++)
        {
            kit.Clock.UtcNow = _noon.AddMinutes(i);
            results.Add(await kit.Receiver.ReceiveAsync(Kit.Email($"m{i}@example.com"), "mime", dispatch: false, TestContext.Current.CancellationToken));
        }

        // Assert
        Assert.All(results.Take(3), result => Assert.Equal(EmailInboundStatus.Accepted, result.Status));
        Assert.Equal(EmailInboundStatus.Quarantined, results[3].Status);
        Assert.Equal(3, kit.Inbox.Accepted.Count);

        var held = Assert.Single(kit.Quarantine.Items);
        Assert.Equal(EmailQuarantineCauses.SenderThrottled, held.Cause);
        Assert.Equal(EmailQuarantineHolders.Receiver, held.Holder);
        Assert.Equal("ann@example.com", held.Sender);
        Assert.Equal("address-support", held.AddressId);
        Assert.Equal("m3@example.com", held.MessageId);
        Assert.Contains("4 emails in 15 minutes", held.Detail, StringComparison.Ordinal);
        Assert.Equal(held.ItemId, results[3].QuarantineItemId);
    }

    [Fact]
    public async Task UnderThreshold_Passes()
    {
        // Arrange: three allowed in 15 minutes; four sent, but the first falls out of the window before the fourth.
        var kit = new Kit(maxMessages: 3, windowMinutes: 15);
        var minutes = new[] { 0, 5, 10, 16 };

        // Act
        var results = new List<EmailInboundResult>();

        foreach (var minute in minutes)
        {
            kit.Clock.UtcNow = _noon.AddMinutes(minute);
            results.Add(await kit.Receiver.ReceiveAsync(Kit.Email($"m{minute}@example.com"), "mime", dispatch: false, TestContext.Current.CancellationToken));
        }

        // Assert
        Assert.All(results, result => Assert.Equal(EmailInboundStatus.Accepted, result.Status));
        Assert.Equal(4, kit.Inbox.Accepted.Count);
        Assert.Empty(kit.Quarantine.Items);
    }

    [Fact]
    public async Task AnotherSender_IsCountedApart()
    {
        // Arrange
        var kit = new Kit(maxMessages: 1, windowMinutes: 15);
        kit.Clock.UtcNow = _noon;

        // Act
        var first = await kit.Receiver.ReceiveAsync(Kit.Email("a1@example.com"), "mime", dispatch: false, TestContext.Current.CancellationToken);
        var other = await kit.Receiver.ReceiveAsync(Kit.Email("b1@example.com", from: "bob@example.com"), "mime", dispatch: false, TestContext.Current.CancellationToken);
        var second = await kit.Receiver.ReceiveAsync(Kit.Email("a2@example.com"), "mime", dispatch: false, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(EmailInboundStatus.Accepted, first.Status);
        Assert.Equal(EmailInboundStatus.Accepted, other.Status);
        Assert.Equal(EmailInboundStatus.Quarantined, second.Status);
    }

    [Fact]
    public async Task ThrottleOff_NothingIsCounted()
    {
        // Arrange
        var kit = new Kit(maxMessages: 0, windowMinutes: 15);
        kit.Clock.UtcNow = _noon;

        // Act
        for (var i = 0; i < 10; i++)
        {
            await kit.Receiver.ReceiveAsync(Kit.Email($"x{i}@example.com"), "mime", dispatch: false, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal(10, kit.Inbox.Accepted.Count);
        Assert.Empty(kit.Windows.Windows);
    }

    [Fact]
    public async Task Released_IsReceivedWithoutTheThrottle()
    {
        // Arrange
        var kit = new Kit(maxMessages: 1, windowMinutes: 15);
        kit.Clock.UtcNow = _noon;
        await kit.Receiver.ReceiveAsync(Kit.Email("r1@example.com"), "mime", dispatch: false, TestContext.Current.CancellationToken);
        await kit.Receiver.ReceiveAsync(Kit.Email("r2@example.com"), "mime", dispatch: false, TestContext.Current.CancellationToken);
        var held = Assert.Single(kit.Quarantine.Items);

        // Act
        var released = await kit.Receiver.ReceiveReleasedAsync(EmailQuarantinePayload.Read(held), held.Source, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(EmailInboundStatus.Accepted, released.Status);
        Assert.Equal(2, kit.Inbox.Accepted.Count);
        Assert.Equal("r2@example.com", kit.Inbox.Accepted[1].DeliveryId);
    }

    [Fact]
    public async Task Released_AFormOnTheBusinessOwnSite_IsStillWithAnAddressNobodyChecked()
    {
        // Arrange: the visitor's second message through the website's form is held back.
        var kit = new Kit(maxMessages: 1, windowMinutes: 15);
        kit.Clock.UtcNow = _noon;

        foreach (var messageId in new[] { "f1@contoso.com", "f2@contoso.com" })
        {
            var email = Kit.Email(messageId, from: Kit.FormAddress);
            email.ReplyTo = new InboundEmailAddress("ann@example.com", "Ann Lee");
            email.IsFromDomainAuthenticated = true;
            await kit.Receiver.ReceiveAsync(email, "imap", dispatch: false, TestContext.Current.CancellationToken);
        }

        var held = Assert.Single(kit.Quarantine.Items);

        // Act
        var released = await kit.Receiver.ReceiveReleasedAsync(EmailQuarantinePayload.Read(held), held.Source, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(EmailInboundStatus.Accepted, released.Status);
        var message = JsonSerializer.Deserialize<OmnichannelMessage>(kit.Inbox.Accepted[1].Payload);
        Assert.Equal("ann@example.com", message.CustomerAddress);
        Assert.False(message.GetEmailMetadata().IsFromDomainAuthenticated);
    }

    [Fact]
    public void WindowId_NeverHoldsTheSendersAddress()
    {
        // Act
        var id = InboundSenderThrottle.WindowId("address-support", "ann@example.com");

        // Assert
        Assert.StartsWith("address-support:", id, StringComparison.Ordinal);
        Assert.DoesNotContain("ann", id, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class Kit
    {
        /// <summary>
        /// The business's own address its website's form sends from.
        /// </summary>
        public const string FormAddress = "forms@contoso.com";

        private readonly OmnichannelChannelEndpoint _support;

        public Kit(int maxMessages, int windowMinutes)
        {
            _support = new OmnichannelChannelEndpoint
            {
                ItemId = "address-support",
                Value = "support@contoso.com",
                Capabilities = [OmnichannelConstants.Channels.Email],
            };
            _support.Put(new EmailAddressSettings
            {
                InboundThrottle = new EmailInboundThrottleSettings { MaxMessages = maxMessages, WindowMinutes = windowMinutes },
            });

            var endpointManager = new Mock<IOmnichannelChannelEndpointManager>();
            endpointManager
                .Setup(manager => manager.GetByServiceAddressAsync(OmnichannelConstants.Channels.Email, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, string address, CancellationToken _) =>
                    string.Equals(address, "support@contoso.com", StringComparison.OrdinalIgnoreCase)
                        ? _support
                        : string.Equals(address, FormAddress, StringComparison.OrdinalIgnoreCase)
                            ? new OmnichannelChannelEndpoint { ItemId = "address-forms", Value = FormAddress, Capabilities = [OmnichannelConstants.Channels.Email] }
                            : null);

            var throttle = new InboundSenderThrottle(Windows, new KeyedDistributedLock(), Clock);

            Receiver = new EmailInboundReceiver(
                endpointManager.Object,
                Mock.Of<IMessagingAttachmentStore>(),
                [Inbox],
                [],
                Mock.Of<IEmailDeliveryEventProcessor>(),
                Mock.Of<IEmailSentMessageFinder>(),
                new InMemoryEmailDeliveryLog(),
                throttle,
                Quarantine,
                Clock,
                NullLogger<EmailInboundReceiver>.Instance);
        }

        public SettableClock Clock { get; } = new();

        public RecordingInbox Inbox { get; } = new();

        public RecordingQuarantine Quarantine { get; } = new();

        public InMemoryWindows Windows { get; } = new();

        public EmailInboundReceiver Receiver { get; }

        public static InboundEmail Email(string messageId, string from = "Ann@Example.com")
            => new()
            {
                From = new InboundEmailAddress(from, "Ann Lee"),
                To = [new InboundEmailAddress("support@contoso.com")],
                Subject = "Help",
                TextBody = "Please help.",
                MessageId = messageId,
            };
    }

    internal sealed class SettableClock : IClock
    {
        public DateTime UtcNow { get; set; } = _noon;

        public ITimeZone[] GetTimeZones()
            => [];

        public ITimeZone GetTimeZone(string timeZoneId)
            => null;

        public ITimeZone GetSystemTimeZone()
            => null;

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
            => dateTimeOffset;
    }

    internal sealed class InMemoryWindows : IEmailInboundSenderWindowStore
    {
        public Dictionary<string, EmailInboundSenderWindow> Windows { get; } = new(StringComparer.Ordinal);

        public Task<EmailInboundSenderWindow> FindAsync(string id, CancellationToken cancellationToken = default)
            => Task.FromResult(Windows.GetValueOrDefault(id));

        public Task SaveAsync(EmailInboundSenderWindow window, CancellationToken cancellationToken = default)
        {
            Windows[window.ItemId] = window;

            return Task.CompletedTask;
        }

        public Task<int> DeleteOlderThanAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default)
        {
            var stale = Windows.Values.Where(window => window.LastReceivedUtc < beforeUtc).Select(window => window.ItemId).ToList();

            stale.ForEach(id => Windows.Remove(id));

            return Task.FromResult(stale.Count);
        }
    }

    internal sealed class RecordingQuarantine : IEmailQuarantine
    {
        public List<EmailQuarantineItem> Items { get; } = [];

        public Task<EmailQuarantineItem> QuarantineAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
        {
            item.ItemId ??= $"q-{Items.Count + 1}";
            Items.Add(item);

            return Task.FromResult(item);
        }

        public Task<EmailQuarantineItem> FindAsync(string id, CancellationToken cancellationToken = default)
            => Task.FromResult(Items.FirstOrDefault(item => item.ItemId == id));

        public Task<bool> ReleaseAsync(string id, string decidedBy, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> DismissAsync(string id, string decidedBy, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<(IReadOnlyList<EmailQuarantineItem> Items, int Total)> PageAsync(EmailQuarantineQuery query, int page, int pageSize, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<EmailQuarantineItem>, int)>((Items, Items.Count));

        public Task<int> PruneAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default)
            => Task.FromResult(0);
    }

    internal sealed class RecordingInbox : IProviderWebhookInbox
    {
        public List<ProviderWebhookInboxDelivery> Accepted { get; } = [];

        public Task<ProviderWebhookInboxAcceptanceResult> AcceptAsync(ProviderWebhookInboxDelivery delivery, CancellationToken cancellationToken = default)
        {
            Accepted.Add(delivery);

            return Task.FromResult(new ProviderWebhookInboxAcceptanceResult { Status = ProviderWebhookInboxAcceptanceStatus.Accepted, MessageId = $"inbox-{Accepted.Count}" });
        }

        public Task<bool> DispatchAsync(string messageId, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task DispatchHandlerAsync(string handlerName, string payload, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<bool> SettleClaimAsync(string messageId, string ownerToken, long fenceToken, bool succeeded, string errorType, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<int> DispatchDueAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(0);
    }
}
