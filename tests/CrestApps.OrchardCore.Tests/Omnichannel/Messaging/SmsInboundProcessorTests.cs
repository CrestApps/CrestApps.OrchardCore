using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.Routers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Notifications;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Sms;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

public class SmsInboundProcessorTests
{
    [Fact]
    public async Task NewInbound_WithAgentRoute_CreatesAssignedConversation()
    {
        var routing = new MessagingInboundRouting { TargetType = ConversationRouteTargetType.Agent, TargetId = "agent-3" };
        var harness = new Harness(routing: routing);

        var message = Harness.InboundMessage("Hi there");
        var conversation = await harness.Processor.ProcessAsync(message, TestContext.Current.CancellationToken);

        Assert.NotNull(conversation);
        Assert.Equal(ConversationOwnerType.Personal, conversation.OwnerType);
        Assert.Equal("agent-3", conversation.AssignedAgentId);
        Assert.Equal(ConversationAssignmentStatus.Assigned, conversation.AssignmentStatus);
        Assert.Equal(1, conversation.UnreadCount);
        Assert.Equal(conversation.ItemId, message.ConversationId);
        Assert.NotNull(harness.CreatedConversation);
        harness.Notifier.Verify(n => n.NewInboundMessageAsync(It.IsAny<MessagingInboundNotification>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task NewInbound_RoutedToAnAgent_TellsTheAgentItWasAssignedToThem_BeforeTheMessage()
    {
        var routing = new MessagingInboundRouting { TargetType = ConversationRouteTargetType.Agent, TargetId = "agent-3" };
        var harness = new Harness(routing: routing);
        var events = new List<string>();
        MessagingAssignmentNotification assignment = null;

        harness.Notifier
            .Setup(n => n.ConversationAssignedAsync(It.IsAny<MessagingAssignmentNotification>(), It.IsAny<CancellationToken>()))
            .Callback<MessagingAssignmentNotification, CancellationToken>((notification, _) =>
            {
                assignment = notification;
                events.Add("assigned");
            })
            .Returns(Task.CompletedTask);
        harness.Notifier
            .Setup(n => n.NewInboundMessageAsync(It.IsAny<MessagingInboundNotification>(), It.IsAny<CancellationToken>()))
            .Callback(() => events.Add("inbound"))
            .Returns(Task.CompletedTask);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("Hi there"), TestContext.Current.CancellationToken);

        Assert.Equal(["assigned", "inbound"], events);
        Assert.NotNull(assignment);
        Assert.Equal(conversation.ItemId, assignment.ConversationId);
        Assert.Equal("agent-3", assignment.AssignedAgentId);
        Assert.Null(assignment.AssignedByAgentId);
        Assert.Null(assignment.PreviousAgentId);
        Assert.False(assignment.IsTransfer);
        Assert.Equal("SMS", assignment.Channel);
        Assert.Equal(conversation.ContactAddress, assignment.ContactAddress);
        Assert.Equal("Hi there", assignment.Preview);
    }

    [Fact]
    public async Task NewInbound_WithNoRoute_AnnouncesNoAssignment()
    {
        var harness = new Harness(routing: null);

        await harness.Processor.ProcessAsync(Harness.InboundMessage("Hi"), TestContext.Current.CancellationToken);

        harness.Notifier.Verify(n => n.ConversationAssignedAsync(It.IsAny<MessagingAssignmentNotification>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task NewInbound_AnnouncesItsChannelAndCustomer_SoTheWorkspaceCanBadgeThatChannelsTab()
    {
        var harness = new Harness(routing: null, contactContentItemId: "contact-9");
        MessagingInboundNotification announced = null;

        harness.Notifier
            .Setup(n => n.NewInboundMessageAsync(It.IsAny<MessagingInboundNotification>(), It.IsAny<CancellationToken>()))
            .Callback<MessagingInboundNotification, CancellationToken>((notification, _) => announced = notification)
            .Returns(Task.CompletedTask);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("hi"), TestContext.Current.CancellationToken);

        Assert.NotNull(announced);
        Assert.Equal("SMS", announced.Channel);
        Assert.Equal(conversation.GetCustomerKey(), announced.CustomerKey);
        Assert.Equal("SMS", conversation.Channel);
    }

    [Fact]
    public async Task Inbound_OnAChannelNoFeatureServes_IsNotTurnedIntoAConversation()
    {
        var harness = new Harness(routing: null);
        var message = Harness.InboundMessage("hello");
        message.Channel = "WhatsApp";

        var conversation = await harness.Processor.ProcessAsync(message, TestContext.Current.CancellationToken);

        Assert.Null(conversation);
        Assert.Null(harness.CreatedConversation);
    }

    [Fact]
    public async Task NewInbound_WithNoRoute_LandsInUnassignedInbox()
    {
        var harness = new Harness(routing: null);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("hello"), TestContext.Current.CancellationToken);

        Assert.NotNull(conversation);
        Assert.Equal(ConversationAssignmentStatus.Unassigned, conversation.AssignmentStatus);
        Assert.Null(conversation.AssignedAgentId);
    }

    [Fact]
    public async Task NewInbound_WhileAutomatedActivityActive_YieldsToTheAiPath()
    {
        var harness = new Harness(routing: null)
        {
            AutomatedActivity = new OmnichannelActivity { Status = ActivityStatus.AwaitingCustomerAnswer },
        };

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("hello"), TestContext.Current.CancellationToken);

        Assert.Null(conversation);
        Assert.Null(harness.CreatedConversation);
    }

    // A number whose text entry point routes to an AI agent: the AI takes the customer's first text, so the workspace
    // records nothing, routes nothing and announces nothing, exactly as for a conversation the AI started itself.
    [Fact]
    public async Task NewInbound_ToANumberRoutedToAnAIAgent_YieldsToTheAI()
    {
        var starter = new Mock<IMessagingAIConversationStarter>();
        starter
            .Setup(s => s.TryStartAsync(It.IsAny<OmnichannelMessage>(), It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var harness = new Harness(routing: null, aiConversationStarter: starter.Object);
        var message = Harness.InboundMessage("Is the blue sedan still available?");

        var conversation = await harness.Processor.ProcessAsync(message, TestContext.Current.CancellationToken);

        Assert.Null(conversation);
        Assert.Null(harness.CreatedConversation);
        Assert.Null(message.ConversationId);
        harness.Notifier.Verify(n => n.NewInboundMessageAsync(It.IsAny<MessagingInboundNotification>(), It.IsAny<CancellationToken>()), Times.Never);
        starter.Verify(s => s.TryStartAsync(message, It.Is<OmnichannelChannelEndpoint>(endpoint => endpoint.ItemId == "endpoint-1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    // The starter declines a number that is not routed to an AI agent, or a customer a person is already talking to;
    // the text then reaches people as it always did.
    [Fact]
    public async Task NewInbound_WhenNoAIConversationStarts_LandsInTheInbox()
    {
        var starter = new Mock<IMessagingAIConversationStarter>();
        starter
            .Setup(s => s.TryStartAsync(It.IsAny<OmnichannelMessage>(), It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var harness = new Harness(routing: null, aiConversationStarter: starter.Object);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("hello"), TestContext.Current.CancellationToken);

        Assert.NotNull(conversation);
        Assert.Same(conversation, harness.CreatedConversation);
    }

    [Fact]
    public async Task ExistingConversation_WhileAutomatedActivityActive_YieldsToTheAiPath()
    {
        // A contact who texted a person before an automated conversation started already has a human thread. While
        // the AI is answering them that thread must stay quiet: recording the text here as well is how every
        // message the AI handled reached the thread twice, and routing it announced a conversation to the queue
        // and started a first-response clock while the AI was still the one replying.
        var existing = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "conv-existing",
            ServiceAddress = "+15553334444",
            ContactAddress = "+15551112222",
            OwnerType = ConversationOwnerType.Personal,
            AssignmentStatus = ConversationAssignmentStatus.Unassigned,
            UnreadCount = 2,
        };

        var harness = new Harness(routing: null, existing: existing)
        {
            AutomatedActivity = new OmnichannelActivity { Status = ActivityStatus.AwaitingCustomerAnswer },
        };

        var message = Harness.InboundMessage("Yes");
        var conversation = await harness.Processor.ProcessAsync(message, TestContext.Current.CancellationToken);

        Assert.Null(conversation);
        Assert.Null(message.ConversationId);
        Assert.Equal(2, existing.UnreadCount);
        harness.ConversationStore.Verify(s => s.UpdateAsync(It.IsAny<MessagingConversation>(), It.IsAny<CancellationToken>()), Times.Never);
        harness.Notifier.Verify(n => n.NewInboundMessageAsync(It.IsAny<MessagingInboundNotification>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(ActivityStatus.Completed)]
    [InlineData(ActivityStatus.Cancelled)]
    [InlineData(ActivityStatus.Failed)]
    [InlineData(ActivityStatus.Purged)]
    public async Task ProcessAsync_WhenAutomatedActivityIsTerminal_CreatesHumanConversation(ActivityStatus status)
    {
        // A finished automated activity - however it finished - must not keep the number locked away from the
        // human inbox, otherwise one failed AI turn silently drops every later text from that contact.
        var harness = new Harness(routing: null)
        {
            AutomatedActivity = new OmnichannelActivity { Status = status },
        };

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("hello"), TestContext.Current.CancellationToken);

        Assert.NotNull(conversation);
        Assert.NotNull(harness.CreatedConversation);
    }

    [Fact]
    public async Task Inbound_OptOutKeyword_ClosesConversation()
    {
        var harness = new Harness(routing: null);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("STOP"), TestContext.Current.CancellationToken);

        Assert.NotNull(conversation);
        Assert.Equal(ConversationStatus.Closed, conversation.Status);
    }

    [Theory]
    [InlineData("Yes")]
    [InlineData("Yes.")]
    [InlineData("START")]
    public async Task Inbound_OptInKeyword_WhenTheContactIsNotOptedOut_SendsNothing(string body)
    {
        // "YES" is an opt-in keyword AND the most ordinary answer there is: an automated agent opens by asking a
        // yes/no question. Answering it must not be read as a resubscribe, because the confirmation would land as a
        // second, unrelated message on top of the agent's real reply — which is exactly the duplicate a customer
        // sees as the bot texting twice. With nothing to opt back into, there is nothing to confirm.
        var harness = new Harness(routing: null, contactContentItemId: "contact-1", contactOptedOut: false);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage(body), TestContext.Current.CancellationToken);

        Assert.NotNull(conversation);
        Assert.NotEqual(ConversationStatus.Closed, conversation.Status);
        harness.Dispatcher.Verify(
            d => d.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Inbound_OptInKeyword_WhenTheContactIsOptedOut_ConfirmsTheResubscribe()
    {
        // The keyword still has to work for the person it exists for: someone who opted out and is asking to be
        // reachable again gets the confirmation, and the thread is reopened so their next message keeps its history.
        var harness = new Harness(routing: null, contactContentItemId: "contact-1", contactOptedOut: true);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("YES"), TestContext.Current.CancellationToken);

        Assert.NotNull(conversation);
        Assert.Equal(ConversationStatus.Open, conversation.Status);
        harness.Dispatcher.Verify(
            d => d.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Inbound_OptOutKeyword_AlwaysConfirms_EvenWhenTheContactIsNotOptedOut()
    {
        // STOP and HELP are unconditional: the carrier rules require an answer however the conversation is going,
        // so the gate that quiets a redundant opt-in must never quiet these.
        var harness = new Harness(routing: null, contactContentItemId: "contact-1", contactOptedOut: false);

        await harness.Processor.ProcessAsync(Harness.InboundMessage("STOP"), TestContext.Current.CancellationToken);

        harness.Dispatcher.Verify(
            d => d.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ExistingConversation_AppendsAndKeepsAssignment()
    {
        var existing = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "conv-existing",
            ServiceAddress = "+15553334444",
            ContactAddress = "+15551112222",
            OwnerType = ConversationOwnerType.Personal,
            OwnerId = "agent-owner",
            AssignedAgentId = "agent-owner",
            AssignmentStatus = ConversationAssignmentStatus.Assigned,
            UnreadCount = 2,
        };

        var harness = new Harness(routing: null, existing: existing);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("another"), TestContext.Current.CancellationToken);

        Assert.Same(existing, conversation);
        Assert.Equal("agent-owner", conversation.AssignedAgentId);
        Assert.Equal(3, conversation.UnreadCount);
        Assert.Null(harness.CreatedConversation);
        // A message on a thread the agent already holds is news about the message, not an assignment.
        harness.Notifier.Verify(n => n.ConversationAssignedAsync(It.IsAny<MessagingAssignmentNotification>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_SerializesTheThread_OnTheAddressPairLock()
    {
        // A per-thread lock is what stops two texts arriving in the same second from creating two conversations
        // for one number pair.
        var harness = new Harness(routing: null);

        await harness.Processor.ProcessAsync(Harness.InboundMessage("hello"), TestContext.Current.CancellationToken);

        Assert.Contains("MessagingConversation:SMS:+15553334444:+15551112222", harness.DistributedLock.AcquiredKeys);
    }

    [Fact]
    public async Task ProcessAsync_WhenTheThreadLockIsNotAcquired_Throws()
    {
        // Dropping the message would lose it. Throwing lets the durable provider inbox retry the delivery.
        var harness = new Harness(routing: null, lockAcquired: false);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Processor.ProcessAsync(Harness.InboundMessage("hello"), TestContext.Current.CancellationToken));

        Assert.Null(harness.CreatedConversation);
    }

    [Fact]
    public async Task ProcessAsync_WhenAnotherNodeCreatedTheThreadFirst_ReReadsItInsteadOfCreatingASecond()
    {
        // The unique index on the address pair is the last line of defence when two nodes race past the lock.
        // Losing that race must land the message on the winner's thread, not fail the delivery.
        var winner = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "conv-winner",
            ServiceAddress = "+15553334444",
            ContactAddress = "+15551112222",
            OwnerType = ConversationOwnerType.Personal,
            AssignmentStatus = ConversationAssignmentStatus.Unassigned,
        };

        var harness = new Harness(routing: null, createConflictsWith: winner);

        var conversation = await harness.Processor.ProcessAsync(Harness.InboundMessage("hello"), TestContext.Current.CancellationToken);

        Assert.Same(winner, conversation);
        Assert.Equal(1, winner.UnreadCount);
    }

    private sealed class Harness
    {
        public Mock<IMessagingRealTimeNotifier> Notifier { get; } = new();

        public FakeDistributedLock DistributedLock { get; } = new();

        public MessagingConversation CreatedConversation { get; private set; }

        public OmnichannelActivity AutomatedActivity { get; set; }

        public Mock<IMessagingConversationStore> ConversationStore { get; } = new();

        public MessagingInboundProcessor Processor { get; }

        /// <summary>
        /// The dispatcher the keyword confirmations go through, so a test can assert one was (or was not) sent.
        /// </summary>
        public Mock<ISmsDispatcher> Dispatcher { get; } = MessagingTestChannels.AcceptingDispatcher();

        public Harness(
            MessagingInboundRouting routing,
            MessagingConversation existing = null,
            bool lockAcquired = true,
            MessagingConversation createConflictsWith = null,
            string contactContentItemId = null,
            bool contactOptedOut = false,
            IMessagingAIConversationStarter aiConversationStarter = null)
        {
            var endpoint = new OmnichannelChannelEndpoint { ItemId = "endpoint-1", Channel = "SMS", Value = "+15553334444" };

            var endpointManager = new Mock<IOmnichannelChannelEndpointManager>();
            endpointManager.Setup(m => m.GetByServiceAddressAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(endpoint);

            var activityStore = new Mock<IOmnichannelActivityStore>();
            activityStore.Setup(s => s.GetAsync(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<string>(), It.IsAny<ActivityInteractionType>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => AutomatedActivity);

            var conversationStore = ConversationStore;
            var reads = 0;

            conversationStore.Setup(s => s.FindByAddressesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    reads++;

                    // The first read misses (the thread does not exist yet); once the conflicting create has been
                    // observed, the second read finds the row the other node committed.
                    return createConflictsWith is not null && reads > 1
                        ? createConflictsWith
                        : existing;
                });

            if (createConflictsWith is null)
            {
                conversationStore.Setup(s => s.CreateAsync(It.IsAny<MessagingConversation>(), It.IsAny<CancellationToken>()))
                    .Returns(ValueTask.CompletedTask)
                    .Callback<MessagingConversation, CancellationToken>((c, _) => CreatedConversation = c);
            }
            else
            {
                conversationStore.Setup(s => s.CreateAsync(It.IsAny<MessagingConversation>(), It.IsAny<CancellationToken>()))
                    .Returns(() => ValueTask.FromException(new InvalidOperationException("UNIQUE constraint failed: UQ_MessagingConversationIndex_Addresses")));
            }

            conversationStore.Setup(s => s.UpdateAsync(It.IsAny<MessagingConversation>(), It.IsAny<CancellationToken>()))
                .Returns(ValueTask.CompletedTask);

            var contactResolver = new Mock<IMessagingContactResolver>();
            contactResolver.Setup(r => r.ResolveContactContentItemIdAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(() => ValueTask.FromResult(contactContentItemId));

            var routers = new IMessagingInboundRouter[]
            {
                new ExistingConversationRouter(),
                new EndpointRouteRouter(),
                new FallbackRouter(),
            };

            var contentManager = new Mock<IContentManager>();

            if (contactContentItemId is not null)
            {
                var contact = new ContentItem { ContentType = "Customer", ContentItemId = contactContentItemId };
                contact.Alter<OmnichannelContactPart>(part => part.SetDoNotSms(contactOptedOut, DateTime.UtcNow));

                contentManager.Setup(m => m.GetAsync(contactContentItemId, It.IsAny<VersionOptions>()))
                    .ReturnsAsync(contact);
            }

            var session = new Mock<ISession> { DefaultValue = DefaultValue.Mock };
            session.Setup(s => s.SaveAsync(It.IsAny<OmnichannelMessage>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var clock = new Mock<IClock>();
            clock.SetupGet(c => c.UtcNow).Returns(DateTime.UtcNow);

            IDistributedLock distributedLock = lockAcquired
                ? DistributedLock
                : new RefusingDistributedLock();

            var channels = MessagingTestChannels.Resolver(Dispatcher.Object);
            var optOutResolver = new CrestApps.OrchardCore.Tests.Modules.Omnichannel.Sms.SharedNumberOptOutResolver();

            Processor = new MessagingInboundProcessor(
                channels,
                endpointManager.Object,
                activityStore.Object,
                conversationStore.Object,
                contactResolver.Object,
                Notifier.Object,
                new MessagingConversationRouter(routers, channels, MessagingTestChannels.RoutingResolver(routing), NullLogger<MessagingConversationRouter>.Instance),
                new NoOpSmsFirstResponseSlaService(),
                [
                    new SmsKeywordInboundHandler(
                        TestTexts.Sender(Dispatcher.Object),
                        contentManager.Object,
                        optOutResolver,
                        new OptionsWrapper<SmsKeywordReplySettings>(new SmsKeywordReplySettings()),
                        CrestApps.OrchardCore.Tests.Doubles.ConsentDoubles.Over(optOutResolver, contentManager.Object, clock.Object),
                        []),
                ],
                new FakeInboundMediaIngestor(),
                aiConversationStarter is null ? [] : [aiConversationStarter],
                distributedLock,
                new OptionsWrapper<MessagingWorkspaceOptions>(new MessagingWorkspaceOptions()),
                session.Object,
                clock.Object,
                RedactorProviderFactory.Create(),
                NullLogger<MessagingInboundProcessor>.Instance);
        }

        public static OmnichannelMessage InboundMessage(string text)
            => new()
            {
                Channel = "SMS",
                ServiceAddress = "+15553334444",
                CustomerAddress = "+15551112222",
                Content = text,
                IsInbound = true,
                CreatedUtc = DateTime.UtcNow,
            };
    }

    // Never grants the lock, standing in for a node that is already processing this thread.
    private sealed class RefusingDistributedLock : IDistributedLock
    {
        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
            => Task.FromResult<ILocker>(null);

        public Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
            => Task.FromResult<(ILocker, bool)>((null, false));

        public Task<bool> IsLockAcquiredAsync(string key)
            => Task.FromResult(true);
    }
}
