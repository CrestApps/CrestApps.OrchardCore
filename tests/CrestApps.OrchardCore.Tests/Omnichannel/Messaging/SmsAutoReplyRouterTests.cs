using CrestApps.OrchardCore.OutboundRules;
using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.Routers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Sms;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// The number's auto-reply was stored by the editor and sent by nothing: an operator
/// could configure an acknowledgement, see it saved, and watch every contact get silence. These pin that it is
/// sent, and sent once, because an auto-reply on every inbound message is a loop the contact cannot escape.
/// </summary>
public sealed class SmsAutoReplyRouterTests
{
    private static readonly DateTime _now = new(2026, 3, 4, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Sends_TheConfiguredAutoReply_OnTheFirstInboundMessage()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");

        // Act
        await harness.RouteAsync(new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" });

        // Assert
        harness.Dispatcher.Verify(
            dispatcher => dispatcher.SendAsync(It.Is<SmsMessage>(message => message.Body == "Thanks, we got your message."), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Sends_Nothing_WhenNoAutoReplyIsConfigured()
    {
        // Arrange
        var harness = new Harness(autoReply: null);

        // Act
        await harness.RouteAsync(new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" });

        // Assert
        harness.Dispatcher.Verify(
            dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Sends_AtMostOnceADay_PerThread()
    {
        // Arrange
        // A contact who sends three messages in a row should not get three acknowledgements; that is a machine
        // talking over someone who is trying to reach a person.
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        var conversation = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "c1",
            ServiceAddress = "+16502530000",
            ContactAddress = "+16502530001",
            LastAutoReplyUtc = _now.AddHours(-2),
        };

        // Act
        await harness.RouteAsync(conversation);

        // Assert
        harness.Dispatcher.Verify(
            dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Sends_Again_OnceADayHasPassed()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        var conversation = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "c1",
            ServiceAddress = "+16502530000",
            ContactAddress = "+16502530001",
            LastAutoReplyUtc = _now.AddDays(-1).AddMinutes(-1),
        };

        // Act
        await harness.RouteAsync(conversation);

        // Assert
        harness.Dispatcher.Verify(
            dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal(_now, conversation.LastAutoReplyUtc);
    }

    [Fact]
    public async Task Sends_Nothing_WhenTheContactHasJustOptedOut()
    {
        // Arrange
        // The keyword handler owns the one reply a STOP is allowed to receive. An auto-reply on top of it is a
        // second message to someone who has just told us to stop, which is the thing STOP exists to prevent.
        var harness = new Harness(autoReply: "Thanks, we got your message.");

        // Act
        await harness.RouteAsync(
            new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" },
            body: "STOP");

        // Assert
        harness.Dispatcher.Verify(
            dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // Bug: a STOP from a number that no contact holds was dropped, so the number kept getting auto-replies and
    // broadcasts. It is now recorded against the number, and every send path honors it.
    [Fact]
    public async Task Stop_FromANumberNoContactHolds_IsRecordedAgainstTheNumber_AndNothingMoreIsSentThere()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        var conversation = new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" };

        // Act
        await harness.ReceiveAsync(conversation, "STOP");
        harness.Dispatcher.Invocations.Clear();

        await harness.RouteAsync(
            new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" },
            body: "hello?");

        // Assert
        var optOut = Assert.Single(harness.OptOutResolver.AddressOptOuts);
        Assert.Equal("SMS", optOut.Channel);
        Assert.Equal("+16502530001", optOut.Address);
        Assert.Equal(SmsKeywordInboundHandler.OptOutSource, optOut.Source);
        harness.Dispatcher.Verify(
            dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Start_FromANumberOptedOutWithoutAContact_LiftsTheOptOut()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        var conversation = new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" };
        await harness.ReceiveAsync(conversation, "STOP");

        // Act
        await harness.ReceiveAsync(conversation, "START");

        // Assert
        Assert.Empty(harness.OptOutResolver.AddressOptOuts);
        Assert.Equal(ConversationStatus.Open, conversation.Status);
    }

    [Fact]
    public async Task Never_ClaimsTheConversation()
    {
        // Arrange
        // The auto-reply is a side effect, not an ownership decision; claiming would stop the routers that
        // actually place the thread from ever running.
        var harness = new Harness(autoReply: "Thanks, we got your message.");

        // Act
        var claimed = await harness.RouteAsync(new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" });

        // Assert
        Assert.False(claimed);
    }

    [Fact]
    public async Task Sends_Nothing_ToAContactWhoHasOptedOut()
    {
        // Arrange
        // The agent-facing send path refuses an opted-out contact. An automated acknowledgement that slipped
        // past it would be the platform texting someone who asked it not to.
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        harness.AddContact("contact-1", doNotSms: true);

        // Act
        await harness.RouteAsync(new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001", ContactContentItemId = "contact-1" });

        // Assert
        harness.Dispatcher.Verify(
            dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Sends_TheAutoReply_ToAKnownContactWhoHasNotOptedOut()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        harness.AddContact("contact-1", doNotSms: false);

        // Act
        await harness.RouteAsync(new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001", ContactContentItemId = "contact-1" });

        // Assert
        harness.Dispatcher.Verify(
            dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Bug: the auto-reply reached the contact but never the thread, so an agent could not see the contact had already been
    // answered and sent a second "we got your message".
    [Fact]
    public async Task KeepsTheAutoReply_OnTheThread_AsAnAutomaticOutboundMessage()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        var conversation = new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" };

        // Act
        await harness.RouteAsync(conversation);

        // Assert
        var (message, collection) = Assert.Single(harness.Saved);
        Assert.Equal(OmnichannelConstants.CollectionName, collection);
        Assert.False(message.IsInbound);
        Assert.Equal("c1", message.ConversationId);
        Assert.Equal("Thanks, we got your message.", message.Content);
        Assert.Equal("+16502530000", message.ServiceAddress);
        Assert.Equal("+16502530001", message.CustomerAddress);
        Assert.Equal(_now, message.CreatedUtc);
        Assert.Null(message.SentByAgentId);
        Assert.True(message.IsAutomatic());
        Assert.Equal(MessageDeliveryStatus.Sent.ToString(), message.DeliveryStatus);
        Assert.Equal("provider-1", message.ProviderMessageId);
        Assert.True(message.TryGet<OutboundDeliveryState>(out var state));
        Assert.Equal(MessagingOutboundPurpose.AutoReply, state.Purpose);
        Assert.Null(state.NextAttemptUtc);
    }

    // The acknowledgement is not an answer: the contact still waits on a person, so the thread stays unread and its
    // first-response clock keeps running.
    [Fact]
    public async Task KeepingTheAutoReply_LeavesTheThreadUnread_AndTheFirstResponseClockRunning()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        var dueUtc = _now.AddMinutes(30);
        var conversation = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "c1",
            ServiceAddress = "+16502530000",
            ContactAddress = "+16502530001",
            UnreadCount = 2,
            FirstResponseDueUtc = dueUtc,
        };

        // Act
        await harness.RouteAsync(conversation);

        // Assert
        Assert.Single(harness.Saved);
        Assert.False(conversation.IsRead);
        Assert.Equal(2, conversation.UnreadCount);
        Assert.Equal(dueUtc, conversation.FirstResponseDueUtc);
        Assert.Null(conversation.FirstRespondedUtc);
    }

    [Fact]
    public async Task KeepsNothingOnTheThread_WhenNoAutoReplyIsSent()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        var conversation = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "c1",
            ServiceAddress = "+16502530000",
            ContactAddress = "+16502530001",
            LastAutoReplyUtc = _now.AddHours(-2),
        };

        // Act
        await harness.RouteAsync(conversation);

        // Assert
        Assert.Empty(harness.Saved);
    }

    // A refused acknowledgement is shown as failed rather than retried: arriving an hour later, after a person may have
    // answered, it would only confuse the contact.
    [Fact]
    public async Task KeepsARefusedAutoReply_AsFailed_WithoutARetry()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        harness.Dispatcher
            .Setup(dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MessageDispatchResult.Failed("The provider is unreachable."));

        // Act
        await harness.RouteAsync(new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" });

        // Assert
        var (message, _) = Assert.Single(harness.Saved);
        Assert.Equal(MessageDeliveryStatus.Failed.ToString(), message.DeliveryStatus);
        Assert.Equal("The provider is unreachable.", message.ErrorCode);
        Assert.True(message.TryGet<OutboundDeliveryState>(out var state));
        Assert.Null(state.NextAttemptUtc);
    }

    // Held back by the channel (the number is at its sending limit), the acknowledgement waits in the outbox for its turn.
    [Fact]
    public async Task KeepsADeferredAutoReply_Queued_ForTheOutbox()
    {
        // Arrange
        var harness = new Harness(autoReply: "Thanks, we got your message.");
        var retryAfterUtc = _now.AddMinutes(2);
        harness.Dispatcher
            .Setup(dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MessageDispatchResult.Deferred(retryAfterUtc, new LocalizedString("Limit", "The number is at its sending limit.")));

        // Act
        await harness.RouteAsync(new MessagingConversation { Channel = "SMS", ItemId = "c1", ServiceAddress = "+16502530000", ContactAddress = "+16502530001" });

        // Assert
        var (message, _) = Assert.Single(harness.Saved);
        Assert.Equal(MessageDeliveryStatus.Queued.ToString(), message.DeliveryStatus);
        Assert.True(message.TryGet<OutboundDeliveryState>(out var state));
        Assert.Equal(retryAfterUtc, state.NextAttemptUtc);
        Assert.Equal(0, state.Attempts);
        Assert.Equal(MessagingOutboundPurpose.AutoReply, state.Purpose);
    }

    private sealed class Harness
    {
        private readonly AutoReplyRouter _router;
        private readonly SmsKeywordInboundHandler _keywordHandler;
        private readonly IMessagingChannel _channel;
        private readonly OmnichannelChannelEndpoint _endpoint;
        private readonly MessagingInboundRouting _routing;
        private readonly Dictionary<string, ContentItem> _contacts = new(StringComparer.Ordinal);

        public Mock<ISmsDispatcher> Dispatcher { get; } = new();

        public Mock<IContentManager> ContentManager { get; } = new();

        public Mock<ISession> Session { get; } = new();

        public List<(OmnichannelMessage Message, string Collection)> Saved { get; } = [];

        public CrestApps.OrchardCore.Tests.Modules.Omnichannel.Sms.SharedNumberOptOutResolver OptOutResolver { get; } = new();

        public Harness(string autoReply)
        {
            _endpoint = new OmnichannelChannelEndpoint
            {
                ItemId = "e1",
                Channel = "SMS",
                Value = "+16502530000",
            };

            _routing = new MessagingInboundRouting
            {
                TargetType = ConversationRouteTargetType.Queue,
                TargetId = "queue-1",
                AutoReplyMessage = autoReply,
            };

            Dispatcher
                .Setup(dispatcher => dispatcher.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(MessageDispatchResult.Success("provider-1"));

            ContentManager
                .Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
                .ReturnsAsync((string contentItemId, VersionOptions _) => _contacts.TryGetValue(contentItemId, out var contact) ? contact : null);

            Session
                .Setup(session => session.SaveAsync(It.IsAny<OmnichannelMessage>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<object, bool, string, CancellationToken>((entity, checkConcurrency, collection, cancellationToken) => Saved.Add(((OmnichannelMessage)entity, collection)))
                .Returns(Task.CompletedTask);

            var clock = new Mock<IClock>();
            clock.SetupGet(value => value.UtcNow).Returns(_now);

            _router = new AutoReplyRouter(ContentManager.Object, Session.Object, clock.Object);
            _channel = MessagingTestChannels.Sms(Dispatcher.Object, optOutResolver: OptOutResolver);
            _keywordHandler = new SmsKeywordInboundHandler(
                TestTexts.Sender(Dispatcher.Object),
                ContentManager.Object,
                OptOutResolver,
                Options.Create(new SmsKeywordReplySettings()),
                CrestApps.OrchardCore.Tests.Doubles.ConsentDoubles.Over(OptOutResolver, ContentManager.Object, clock.Object),
                []);
        }

        public void AddContact(string contentItemId, bool doNotSms)
        {
            var contact = new ContentItem { ContentItemId = contentItemId, ContentType = "Customer" };
            contact.Alter<OmnichannelContactPart>(part => part.SetDoNotSms(doNotSms, _now));
            _contacts[contentItemId] = contact;
        }

        // Runs the keyword handler's after-receipt step, which applies a STOP or START and sends the one reply owed.
        public Task ReceiveAsync(MessagingConversation conversation, string body)
            => _keywordHandler.ReceivedAsync(
                new MessagingInboundContext
                {
                    Channel = _channel,
                    Message = new OmnichannelMessage { Id = "m1", Channel = "SMS", Content = body },
                    Endpoint = _endpoint,
                    Conversation = conversation,
                },
                TestContext.Current.CancellationToken);

        // Runs the SMS channel's inbound handler first, as the inbound pipeline does, so a carrier keyword silences the
        // auto-reply the same way it does in production.
        public async Task<bool> RouteAsync(MessagingConversation conversation, string body = "hello")
        {
            var message = new OmnichannelMessage { Id = "m1", Channel = "SMS", Content = body };
            var inbound = new MessagingInboundContext
            {
                Channel = _channel,
                Message = message,
                Endpoint = _endpoint,
                Conversation = conversation,
                IsNewConversation = true,
            };

            await _keywordHandler.ReceivingAsync(inbound, TestContext.Current.CancellationToken);

            return await _router.TryRouteAsync(
                new MessagingRoutingContext
                {
                    Trigger = MessagingRoutingTrigger.Inbound,
                    Channel = _channel,
                    Message = message,
                    Endpoint = _endpoint,
                    Routing = _routing,
                    Conversation = conversation,
                    IsNewConversation = true,
                    SuppressAutomatedReplies = inbound.SuppressAutomatedReplies,
                },
                TestContext.Current.CancellationToken);
        }
    }
}
