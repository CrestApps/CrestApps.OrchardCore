using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Notifications;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Documents;
using OrchardCore.Entities;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// Mail the address's sending limits held back, on a real SQLite store: an acknowledgement that would arrive after the
/// conversation was answered is not sent, and held mail can be brought forward to ask for new turns once the limits change.
/// </summary>
public sealed class MessagingOutboxHeldMailTests : IAsyncLifetime
{
    private const string Channel = "Email";
    private const string ServiceAddress = "support@contoso.com";
    private const string ConversationId = "conversation-1";

    private static readonly DateTime _now = new(2026, 11, 27, 15, 30, 0, DateTimeKind.Utc);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"outbox-held-{Guid.NewGuid():N}.db");
    private readonly Mock<IMessagingChannel> _channel = new();
    private readonly Mock<IOutreachEngine> _engine = new();
    private readonly Mock<IMessagingBroadcastStore> _broadcasts = new();
    private readonly List<IOutreachRecipientPolicy> _policies = [];
    private readonly MessagingBroadcastQueueOutcomes _outcomes = new();
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new OmnichannelMessageIndexProvider(), new MessagingOutboxIndexProvider()], OmnichannelConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(OmnichannelConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            await schemaBuilder.CreateMapIndexTableAsync<OmnichannelMessageIndex>(table => table
                .Column<string>("Channel", column => column.WithLength(50))
                .Column<string>("CustomerAddress", column => column.WithLength(255))
                .Column<string>("ServiceAddress", column => column.WithLength(255))
                .Column<DateTime>("CreatedUtc", column => column.NotNull())
                .Column<bool>("IsInbound", column => column.NotNull().WithDefault(false))
                .Column<string>("ConversationId", column => column.WithLength(26))
                .Column<string>("ProviderMessageId", column => column.WithLength(128)),
                collection: OmnichannelConstants.CollectionName);

            await schemaBuilder.CreateMapIndexTableAsync<MessagingOutboxIndex>(table => table
                .Column<string>("Channel", column => column.WithLength(50))
                .Column<string>("ServiceAddress", column => column.WithLength(255))
                .Column<DateTime>("NextAttemptUtc", column => column.NotNull()),
                collection: OmnichannelConstants.CollectionName);

            await transaction.CommitAsync(cancellationToken);
        }

        _channel.SetupGet(channel => channel.Name).Returns(Channel);
        _channel.SetupGet(channel => channel.Capabilities).Returns(new MessagingChannelCapabilities());
        _channel
            .Setup(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MessageDispatchResult.Success("provider-1"));
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task DispatchDueAsync_AHeldAcknowledgement_IsNotSentOnceAPersonAnswered()
    {
        // Arrange: "we got your message" was held at the limit, and an agent replied before its turn came.
        var acknowledgement = Queued("ack", MessagingOutboundPurpose.AutoReply, _now.AddMinutes(-10), nextAttemptUtc: _now.AddMinutes(-1));
        await SaveAsync(acknowledgement, Sent("agent-reply", _now.AddMinutes(-5)));

        // Act
        var accepted = await DispatchAsync();

        // Assert
        Assert.Equal(0, accepted);
        _channel.Verify(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()), Times.Never);

        var stored = await LoadAsync("ack");
        Assert.Equal(MessageDeliveryStatus.Failed.ToString(), stored.DeliveryStatus);
        Assert.Null(stored.GetOrCreate<OutboundDeliveryState>().NextAttemptUtc);
    }

    [Fact]
    public async Task DispatchDueAsync_AHeldAcknowledgement_IsSentWhileTheConversationWaitsForAnAnswer()
    {
        // Arrange: only a broadcast went out after it, which answers nothing.
        var broadcast = Sent("broadcast", _now.AddMinutes(-5));
        broadcast.Put(new MessagingBroadcastLink { BroadcastId = "broadcast-1" });

        await SaveAsync(Queued("ack", MessagingOutboundPurpose.AutoReply, _now.AddMinutes(-10), nextAttemptUtc: _now.AddMinutes(-1)), broadcast);

        // Act
        var accepted = await DispatchAsync();

        // Assert
        Assert.Equal(1, accepted);
        Assert.Equal(MessageDeliveryStatus.Sent.ToString(), (await LoadAsync("ack")).DeliveryStatus);
    }

    [Fact]
    public async Task DispatchDueAsync_AHeldNewsletter_GoesOutWithItsHtmlAndItsOwnUnsubscribeLink()
    {
        // Arrange: a campaign's e-mail held at the address's limit, kept with its text, its HTML and its link.
        var newsletter = Queued("news", MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-10), nextAttemptUtc: _now.AddMinutes(-1));
        var state = newsletter.GetOrCreate<OutboundDeliveryState>();
        state.HtmlBody = "<p>News for <b>you</b></p>";
        state.UnsubscribeUrl = "https://contoso.com/email-preferences?token=t1";
        newsletter.Put(state);

        await SaveAsync(newsletter);

        MessagingOutboundMessage dispatched = null;
        _channel
            .Setup(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()))
            .Callback<MessagingOutboundMessage, CancellationToken>((message, _) => dispatched = message)
            .ReturnsAsync(MessageDispatchResult.Success("provider-1"));

        // Act
        var accepted = await DispatchAsync();

        // Assert
        Assert.Equal(1, accepted);
        Assert.NotNull(dispatched);
        Assert.Equal(("<p>News for <b>you</b></p>", "https://contoso.com/email-preferences?token=t1"), (dispatched.HtmlBody, dispatched.UnsubscribeUrl));
        Assert.Equal(newsletter.Content, dispatched.Body);

        // Once sent, the message forgets the HTML and the link: only a retry needed them, and the conversation keeps
        // the text.
        var stored = (await LoadAsync("news")).GetOrCreate<OutboundDeliveryState>();

        Assert.Equal(((string)null, (string)null), (stored.HtmlBody, stored.UnsubscribeUrl));
        Assert.Equal(newsletter.Content, (await LoadAsync("news")).Content);
    }

    [Fact]
    public async Task DispatchDueAsync_AHeldCampaignE_mailWhoseCampaignWasCanceled_IsDropped_AsSkipped()
    {
        // Arrange: the e-mail is counted under its campaign's outreach run, which was canceled while it waited.
        await SaveAsync(CampaignE_mail("news"));
        _engine.Setup(engine => engine.FindRunAsync("run-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutreachRun { ItemId = "run-1", Status = OutreachRunStatus.Canceled });

        // Act
        var accepted = await DispatchAsync();

        // Assert
        Assert.Equal(0, accepted);
        _channel.Verify(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()), Times.Never());

        var stored = await LoadAsync("news");
        var state = stored.GetOrCreate<OutboundDeliveryState>();

        Assert.Equal(MessageDeliveryStatus.Failed.ToString(), stored.DeliveryStatus);
        Assert.Contains("canceled", state.LastError, StringComparison.Ordinal);
        Assert.Equal(((string)null, (DateTime?)null), (state.HtmlBody, state.NextAttemptUtc));
        Assert.Equal((0, 0, 1), (_outcomes.Find("run-1").Sent, _outcomes.Find("run-1").Failed, _outcomes.Find("run-1").Skipped));
    }

    [Fact]
    public async Task DispatchDueAsync_AHeldBroadcastE_mailWhoseBroadcastWasCanceled_IsDropped()
    {
        // Arrange: a broadcast's e-mail carries the broadcast's id, whose outreach run was canceled while it waited.
        var message = CampaignE_mail("news");
        message.Put(new MessagingBroadcastLink { BroadcastId = "broadcast-1" });
        await SaveAsync(message);
        _broadcasts.Setup(store => store.FindByIdAsync("broadcast-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MessagingBroadcast { ItemId = "broadcast-1", OutreachRunId = "run-1" });
        _engine.Setup(engine => engine.FindRunAsync("run-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutreachRun { ItemId = "run-1", Status = OutreachRunStatus.Canceled });

        // Act
        var accepted = await DispatchAsync();

        // Assert
        Assert.Equal(0, accepted);
        _channel.Verify(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()), Times.Never());
        Assert.Equal(MessageDeliveryStatus.Failed.ToString(), (await LoadAsync("news")).DeliveryStatus);
    }

    [Fact]
    public async Task DispatchDueAsync_AHeldCampaignE_mailToSomeoneWhoOptedOutMeanwhile_IsDropped()
    {
        // Arrange: the run is still sending, but its recipient policies now skip the address.
        await SaveAsync(CampaignE_mail("news"));
        _engine.Setup(engine => engine.FindRunAsync("run-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutreachRun { ItemId = "run-1", Status = OutreachRunStatus.Running });

        var policy = new Mock<IOutreachRecipientPolicy>();
        policy.Setup(value => value.GetSkipReasonAsync(It.IsAny<OutreachRun>(), It.Is<OutreachRecipient>(recipient => recipient.Address == "lena@example.com"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(OutreachConstants.SkipReasons.OptedOut);
        _policies.Add(policy.Object);

        // Act
        await DispatchAsync();

        // Assert
        _channel.Verify(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()), Times.Never());
        Assert.Equal(MessageDeliveryStatus.Failed.ToString(), (await LoadAsync("news")).DeliveryStatus);
        Assert.Equal(1, _outcomes.Find("run-1").Skipped);
    }

    [Fact]
    public async Task DispatchDueAsync_AHeldCampaignE_mailThatMayStillGo_IsSent()
    {
        // Arrange
        await SaveAsync(CampaignE_mail("news"));
        _engine.Setup(engine => engine.FindRunAsync("run-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutreachRun { ItemId = "run-1", Status = OutreachRunStatus.Completed });

        var policy = new Mock<IOutreachRecipientPolicy>();
        policy.Setup(value => value.GetSkipReasonAsync(It.IsAny<OutreachRun>(), It.IsAny<OutreachRecipient>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string)null);
        _policies.Add(policy.Object);

        _channel
            .Setup(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MessageDispatchResult.Success("provider-1"));

        // Act
        var accepted = await DispatchAsync();

        // Assert
        Assert.Equal(1, accepted);
        Assert.Equal((1, 0), (_outcomes.Find("run-1").Sent, _outcomes.Find("run-1").Skipped));
    }

    [Fact]
    public async Task DispatchDueAsync_ANewsletterStillHeld_KeepsItsHtmlAndLinkForItsTurn()
    {
        // Arrange
        var newsletter = Queued("news", MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-10), nextAttemptUtc: _now.AddMinutes(-1));
        var state = newsletter.GetOrCreate<OutboundDeliveryState>();
        state.HtmlBody = "<p>News</p>";
        state.UnsubscribeUrl = "https://contoso.com/email-preferences?token=t1";
        newsletter.Put(state);

        await SaveAsync(newsletter);

        _channel
            .Setup(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MessageDispatchResult.Deferred(_now.AddHours(1), new Microsoft.Extensions.Localization.LocalizedString("held", "The address is at its hourly limit.")));

        // Act
        await DispatchAsync();

        // Assert
        var stored = (await LoadAsync("news")).GetOrCreate<OutboundDeliveryState>();

        Assert.Equal(("<p>News</p>", "https://contoso.com/email-preferences?token=t1"), (stored.HtmlBody, stored.UnsubscribeUrl));
        Assert.True(stored.IsHeld);
    }

    [Fact]
    public async Task BringForwardAsync_MakesOnlyThatEndpointsHeldMailDueNow()
    {
        // Arrange: three emails held under a low limit, and one on another address.
        await SaveAsync(
            Queued("second", MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-20), nextAttemptUtc: _now.AddHours(2)),
            Queued("first", MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-20), nextAttemptUtc: _now.AddHours(1)),
            Queued("third", MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-20), nextAttemptUtc: _now.AddHours(3)),
            Queued("other", MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-20), nextAttemptUtc: _now.AddHours(1), serviceAddress: "sales@contoso.com"));

        // Act
        int moved;

        await using (var session = _store.CreateSession())
        {
            moved = await CreateOutbox(session).BringForwardAsync(Channel, ServiceAddress, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal(3, moved);

        var first = (await LoadAsync("first")).GetOrCreate<OutboundDeliveryState>().NextAttemptUtc;
        var second = (await LoadAsync("second")).GetOrCreate<OutboundDeliveryState>().NextAttemptUtc;
        var third = (await LoadAsync("third")).GetOrCreate<OutboundDeliveryState>().NextAttemptUtc;

        Assert.All(new[] { first, second, third }, nextAttemptUtc => Assert.Equal(_now, nextAttemptUtc));
        Assert.Equal(_now.AddHours(1), (await LoadAsync("other")).GetOrCreate<OutboundDeliveryState>().NextAttemptUtc);
    }

    [Fact]
    public async Task BringForwardAsync_LeavesARetryAfterAFailureWaiting()
    {
        // Arrange: one email held by the limits, and one waiting out its retry after the server refused it.
        var retry = Queued("retry", MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-20), nextAttemptUtc: _now.AddMinutes(30));
        retry.Put(new OutboundDeliveryState { Purpose = MessagingOutboundPurpose.Broadcast, NextAttemptUtc = _now.AddMinutes(30), Attempts = 1 });

        await SaveAsync(
            retry,
            Queued("held", MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-20), nextAttemptUtc: _now.AddHours(1)));

        // Act
        int moved;

        await using (var session = _store.CreateSession())
        {
            moved = await CreateOutbox(session).BringForwardAsync(Channel, ServiceAddress, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal(1, moved);
        Assert.Equal(_now, (await LoadAsync("held")).GetOrCreate<OutboundDeliveryState>().NextAttemptUtc);
        Assert.Equal(_now.AddMinutes(30), (await LoadAsync("retry")).GetOrCreate<OutboundDeliveryState>().NextAttemptUtc);
    }

    // A campaign's e-mail held at the address's limit, counted under its outreach run.
    private static OmnichannelMessage CampaignE_mail(string id)
    {
        var message = Queued(id, MessagingOutboundPurpose.Broadcast, _now.AddMinutes(-10), nextAttemptUtc: _now.AddMinutes(-1));
        var state = message.GetOrCreate<OutboundDeliveryState>();
        state.HtmlBody = "<p>News</p>";
        state.UnsubscribeUrl = "https://contoso.com/email-preferences?token=t1";
        message.Put(state);
        message.Put(new MessagingBroadcastLink { BroadcastId = "run-1" });

        return message;
    }

    private async Task<int> DispatchAsync()
    {
        await using var session = _store.CreateSession();

        var accepted = await CreateOutbox(session).DispatchDueAsync(TestContext.Current.CancellationToken);

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return accepted;
    }

    private MessagingOutbox CreateOutbox(ISession session)
    {
        var resolver = new Mock<IMessagingChannelResolver>();
        resolver.Setup(value => value.GetAll()).Returns([_channel.Object]);
        resolver.Setup(value => value.Get(Channel)).Returns(_channel.Object);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(_now);

        var outcomes = new Mock<IDocumentManager<MessagingBroadcastQueueOutcomes>>();
        outcomes.Setup(value => value.GetOrCreateMutableAsync(It.IsAny<Func<Task<MessagingBroadcastQueueOutcomes>>>())).ReturnsAsync(_outcomes);

        return new MessagingOutbox(
            resolver.Object,
            Mock.Of<IMessagingRealTimeNotifier>(),
            Mock.Of<IMessagingConversationStore>(),
            new FakeAttachmentUrlProvider(),
            outcomes.Object,
            new MessagingHeldBulkMailCheck(_engine.Object, _policies, _broadcasts.Object),
            new OptionsWrapper<MessagingWorkspaceOptions>(new MessagingWorkspaceOptions()),
            session,
            clock.Object,
            NullLogger<MessagingOutbox>.Instance);
    }

    private async Task SaveAsync(params OmnichannelMessage[] messages)
    {
        await using var session = _store.CreateSession();

        foreach (var message in messages)
        {
            await session.SaveAsync(message, false, OmnichannelConstants.CollectionName, TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<OmnichannelMessage> LoadAsync(string id)
    {
        await using var session = _store.CreateSession();

        var messages = await session.Query<OmnichannelMessage, OmnichannelMessageIndex>(collection: OmnichannelConstants.CollectionName)
            .ListAsync(TestContext.Current.CancellationToken);

        return messages.Single(message => message.Id == id);
    }

    private static OmnichannelMessage Queued(string id, MessagingOutboundPurpose purpose, DateTime createdUtc, DateTime nextAttemptUtc, string serviceAddress = ServiceAddress)
    {
        var message = Outbound(id, createdUtc, serviceAddress);
        message.DeliveryStatus = MessageDeliveryStatus.Queued.ToString();
        message.Put(new OutboundDeliveryState { Purpose = purpose, NextAttemptUtc = nextAttemptUtc, IsHeld = true });

        return message;
    }

    private static OmnichannelMessage Sent(string id, DateTime createdUtc)
    {
        var message = Outbound(id, createdUtc, ServiceAddress);
        message.DeliveryStatus = MessageDeliveryStatus.Sent.ToString();

        return message;
    }

    private static OmnichannelMessage Outbound(string id, DateTime createdUtc, string serviceAddress)
        => new()
        {
            Id = id,
            Channel = Channel,
            ServiceAddress = serviceAddress,
            CustomerAddress = "lena@example.com",
            ConversationId = ConversationId,
            Content = id,
            CreatedUtc = createdUtc,
            IsInbound = false,
        };
}
