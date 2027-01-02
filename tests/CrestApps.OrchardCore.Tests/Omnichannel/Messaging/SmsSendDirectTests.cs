using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.RoutingRules;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Notifications;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Infrastructure;
using OrchardCore.Modules;
using OrchardCore.Sms;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

public class SmsSendDirectTests
{
    [Fact]
    public async Task SendDirectAsync_ReusesExistingConversationForTheContact_InsteadOfCreating()
    {
        var existing = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "conv-existing",
            ServiceAddress = "+15553330000",
            ContactAddress = "+15551112222",
            Status = ConversationStatus.Closed,
        };

        var (service, store, dispatcher) = CreateService(existing);

        // The agent composes from a different DID than the existing thread runs on.
        var result = await service.SendDirectAsync("SMS", "+15559998888", "+15551112222", "hi again", "agent-1", TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        store.Verify(s => s.CreateAsync(It.IsAny<MessagingConversation>(), It.IsAny<CancellationToken>()), Times.Never);
        store.Verify(s => s.UpdateAsync(existing, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(ConversationStatus.Open, existing.Status); // reopened
        Assert.Equal("conv-existing", result.Message.ConversationId);
        // Sends from the existing conversation's number, not the composed-from number.
        dispatcher.Verify(d => d.SendAsync(It.Is<SmsMessage>(m => m.From == "+15553330000"), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendDirectAsync_CreatesConversation_WhenNoneExistsForTheContact()
    {
        var (service, store, _) = CreateService(existing: null);

        var result = await service.SendDirectAsync("SMS", "+15559998888", "+15551112222", "hello", "agent-1", TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        store.Verify(s => s.CreateAsync(It.Is<MessagingConversation>(c => c.ContactAddress == "+15551112222" && c.ServiceAddress == "+15559998888"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendDirectAsync_WithoutAnAgent_LetsTheRoutingRulesAssignTheNewConversationAtOnce()
    {
        // Arrange
        var evaluator = new Mock<IMessagingRoutingRuleEvaluator>();
        evaluator
            .Setup(e => e.AssignAsync(It.Is<MessagingRoutingRuleRequest>(r => r.Trigger == MessagingRoutingRuleTriggers.StartedWithoutAgent), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MessagingRoutingRuleRequest request, CancellationToken _) =>
            {
                request.Conversation.AssignedAgentId = "agent-9";
                request.Conversation.AssignmentStatus = ConversationAssignmentStatus.Assigned;

                return new MessagingRoutingRuleMatch(new MessagingRoutingRule { DisplayText = "Workflow texts" }, "agent-9", "user-9");
            });

        var (service, store, _) = CreateService(existing: null, evaluator.Object);

        // Act
        var result = await service.SendDirectAsync("SMS", "+15559998888", "+15551112222", "hello", actingAgentId: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        store.Verify(s => s.CreateAsync(It.Is<MessagingConversation>(c => c.AssignedAgentId == "agent-9"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendDirectAsync_ForACampaign_RecordsItOnTheConversationBeforeTheRoutingRulesReadIt()
    {
        // Arrange: a workflow's follow-up of a power campaign call; a rule naming that campaign must see it at once.
        string campaignSeen = null;
        var evaluator = new Mock<IMessagingRoutingRuleEvaluator>();
        evaluator
            .Setup(e => e.AssignAsync(It.IsAny<MessagingRoutingRuleRequest>(), It.IsAny<CancellationToken>()))
            .Callback((MessagingRoutingRuleRequest request, CancellationToken _) => campaignSeen = request.Conversation.CampaignId)
            .ReturnsAsync((MessagingRoutingRuleMatch)null);

        var existing = new MessagingConversation
        {
            Channel = "SMS",
            ItemId = "conv-existing",
            ServiceAddress = "+15553330000",
            ContactAddress = "+15553334444",
            CampaignId = "preview",
        };

        var (service, store, _) = CreateService(existing: null, evaluator.Object);
        var (otherService, _, _) = CreateService(existing);

        // Act
        var result = await service.SendDirectAsync(new MessagingDirectSendRequest
        {
            Channel = "SMS",
            ServiceAddress = "+15559998888",
            ContactAddress = "+15551112222",
            Body = "Sorry we missed you.",
            Purpose = MessagingOutboundPurpose.Automation,
            CampaignId = "power",
        }, TestContext.Current.CancellationToken);

        await otherService.SendDirectAsync(new MessagingDirectSendRequest
        {
            Channel = "SMS",
            ServiceAddress = "+15553330000",
            ContactAddress = "+15553334444",
            Body = "Sorry we missed you.",
            Purpose = MessagingOutboundPurpose.Automation,
            CampaignId = "power",
        }, TestContext.Current.CancellationToken);

        // Assert: a new thread is the campaign's, and an older thread moves to the campaign the contact is now answering.
        Assert.True(result.Succeeded);
        Assert.Equal("power", campaignSeen);
        store.Verify(s => s.CreateAsync(It.Is<MessagingConversation>(c => c.CampaignId == "power"), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("power", existing.CampaignId);
    }

    [Fact]
    public async Task SendDirectAsync_ByAnAgent_DoesNotTryTheRoutingRules()
    {
        // Arrange
        var evaluator = new Mock<IMessagingRoutingRuleEvaluator>();
        var (service, _, _) = CreateService(existing: null, evaluator.Object);

        // Act
        await service.SendDirectAsync("SMS", "+15559998888", "+15551112222", "hello", "agent-1", TestContext.Current.CancellationToken);

        // Assert
        evaluator.Verify(e => e.AssignAsync(It.IsAny<MessagingRoutingRuleRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static (MessagingConversationService Service, Mock<IMessagingConversationStore> Store, Mock<ISmsDispatcher> Dispatcher) CreateService(MessagingConversation existing, IMessagingRoutingRuleEvaluator evaluator = null)
    {
        var store = new Mock<IMessagingConversationStore>();
        store.Setup(s => s.FindByContactAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        store.Setup(s => s.CreateAsync(It.IsAny<MessagingConversation>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        store.Setup(s => s.UpdateAsync(It.IsAny<MessagingConversation>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);

        var dispatcher = new Mock<ISmsDispatcher>();
        dispatcher.Setup(d => d.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>())).ReturnsAsync(MessageDispatchResult.Success("provider-message-1"));

        var contactResolver = new Mock<IMessagingContactResolver>();
        contactResolver.Setup(r => r.ResolveContactContentItemIdAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<string>(null));

        var session = new Mock<ISession>();
        session.Setup(s => s.SaveAsync(It.IsAny<OmnichannelMessage>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var clock = new Mock<IClock>();
        clock.SetupGet(c => c.UtcNow).Returns(DateTime.UtcNow);

        var service = new MessagingConversationService(
            store.Object,
            MessagingTestChannels.Resolver(dispatcher.Object),
            new Mock<IContentManager>().Object,
            contactResolver.Object,
            new Mock<IMessagingRealTimeNotifier>().Object,
            Mock.Of<IAuthorizationService>(),
            session.Object,
            new NoOpSmsFirstResponseSlaService(),
            new FakeAttachmentUrlProvider(),
            clock.Object,
            NullLogger<MessagingConversationService>.Instance,
            evaluator is null ? null : [evaluator]);

        return (service, store, dispatcher);
    }
}
