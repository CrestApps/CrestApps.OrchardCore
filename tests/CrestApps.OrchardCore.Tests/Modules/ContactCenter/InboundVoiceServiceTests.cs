using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.OutboundRules;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

public sealed partial class InboundVoiceServiceTests
{
    private static readonly DateTime _now = new(2026, 6, 28, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CanRouteOutbound_WhenDialCapabilityHasNoExecutableContract_ReturnsFalse()
    {
        // Arrange
        var harness = new Harness();
        var provider = new Mock<IContactCenterVoiceProvider>();
        provider
            .SetupGet(value => value.Capabilities)
            .Returns(ContactCenterVoiceProviderCapabilities.DialerDial);
        harness.VoiceProviderResolver
            .Setup(value => value.Get("provider"))
            .Returns(provider.Object);
        var service = harness.CreateService();

        // Act
        var canRoute = service.CanRouteOutbound("provider");

        // Assert
        Assert.False(canRoute);
    }

    [Fact]
    public async Task RouteOutboundAsync_WhenDialCapabilityHasNoExecutableContract_FailsClosed()
    {
        // Arrange
        var harness = new Harness();
        var provider = new Mock<IContactCenterVoiceProvider>();
        provider
            .SetupGet(value => value.Capabilities)
            .Returns(ContactCenterVoiceProviderCapabilities.DialerDial);
        harness.VoiceProviderResolver
            .Setup(value => value.Get("provider"))
            .Returns(provider.Object);
        var service = harness.CreateService();

        // Act
        var result = await service.RouteOutboundAsync(
            new ContactCenterDialRequest
            {
                Destination = "+15551234567",
            },
            "provider",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal("dialing_not_supported", result.ErrorCode);
    }

    [Fact]
    public async Task RouteOutboundAsync_WhenDialCapabilityHasExecutableContract_InvokesCallControlProvider()
    {
        // Arrange
        var harness = new Harness();
        var provider = new Mock<IContactCenterVoiceProvider>();
        var callControlProvider = provider.As<IContactCenterVoiceCallControlProvider>();
        provider
            .SetupGet(value => value.Capabilities)
            .Returns(ContactCenterVoiceProviderCapabilities.DialerDial);
        callControlProvider
            .Setup(value => value.DialAsync(It.IsAny<ContactCenterDialRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ContactCenterVoiceProviderResult
            {
                Succeeded = true,
                ProviderCallId = "call-1",
            });
        harness.VoiceProviderResolver
            .Setup(value => value.Get("provider"))
            .Returns(provider.Object);
        var service = harness.CreateService();

        // Act
        var result = await service.RouteOutboundAsync(
            new ContactCenterDialRequest
            {
                Destination = "+15551234567",
                AttemptKey = TestOutbound.Attempt("+15551234567"),
            },
            "provider",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("call-1", result.ProviderCallId);
        callControlProvider.Verify(
            value => value.DialAsync(
                It.Is<ContactCenterDialRequest>(request => request.Destination == "+15551234567"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenAgentAvailable_CreatesInboundActivityAndOffersAgent()
    {
        // Arrange
        var harness = new Harness();

        harness.ChannelEndpointManager
            .Setup(m => m.GetByServiceAddressAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<OmnichannelChannelEndpoint>(new OmnichannelChannelEndpoint { ItemId = "ep1", Channel = "Phone", Value = "+15553334444" }));

        harness.SubjectFlowSettingsService
            .Setup(m => m.GetConfiguredFlowSettingsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SubjectFlowSettings { Channel = "Phone", ChannelEndpointId = "ep1", SubjectContentType = "CallSubject", CampaignId = "camp1" }]);

        harness.ContactLookup
            .Setup(m => m.FindContactItemIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["contact1"]);

        harness.ContentManager
            .Setup(m => m.GetAsync("contact1", It.IsAny<VersionOptions>()))
            .ReturnsAsync(new ContentItem { ContentType = "Customer" });

        harness.ContentManager
            .Setup(m => m.NewAsync("CallSubject"))
            .ReturnsAsync(new ContentItem { ContentType = "CallSubject" });

        var activity = new OmnichannelActivity { ItemId = "act1" };
        harness.ActivityManager
            .Setup(m => m.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);

        harness.QueueManager
            .Setup(m => m.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ActivityQueue { ItemId = "q1", Enabled = true, InboundChannelEndpointId = "ep1" }]);

        var interaction = new Interaction { ItemId = "int1" };
        harness.InteractionManager
            .Setup(m => m.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);
        harness.InteractionManager
            .Setup(m => m.FindByActivityIdAsync("act1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);

        harness.QueueService
            .Setup(m => m.EnqueueAsync("act1", "q1", It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueueItem { ItemId = "qi1", ActivityItemId = "act1", QueueId = "q1" });

        harness.AssignmentService
            .Setup(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActivityReservation { ItemId = "r1", AgentId = "a1", ActivityItemId = "act1", QueueId = "q1" });

        harness.AgentManager
            .Setup(m => m.FindByIdAsync("a1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentProfile { ItemId = "a1", UserId = "u1" });

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Routed, result.Reason);
        Assert.False(result.Queued);
        Assert.Equal("u1", result.AgentUserId);
        Assert.Equal("act1", result.ActivityItemId);
        Assert.Equal("q1", result.QueueId);

        Assert.Equal(ActivityKind.Call, activity.Kind);
        Assert.Equal(ActivitySources.Inbound, activity.Source);
        Assert.Equal("CallSubject", activity.SubjectContentType);
        Assert.Equal(ActivityAssignmentStatus.Available, activity.AssignmentStatus);
        Assert.NotNull(activity.Subject);

        Assert.Equal(InteractionChannel.Voice, interaction.Channel);
        Assert.Equal(InteractionDirection.Inbound, interaction.Direction);
        harness.OfferSynchronizationService.Verify(
            service => service.ReconcileEndedOfferAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenMultipleContactsMatch_LeavesContactUnresolvedAndRoutesActivity()
    {
        // Arrange
        var harness = new Harness();

        harness.ChannelEndpointManager
            .Setup(manager => manager.GetByServiceAddressAsync(
                "Phone",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<OmnichannelChannelEndpoint>(
                new OmnichannelChannelEndpoint
                {
                    ItemId = "ep1",
                    Channel = "Phone",
                    Value = "+15553334444",
                }));

        harness.SubjectFlowSettingsService
            .Setup(service => service.GetConfiguredFlowSettingsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new SubjectFlowSettings
                {
                    Channel = "Phone",
                    ChannelEndpointId = "ep1",
                    SubjectContentType = "CallSubject",
                },
            ]);

        harness.ContactLookup
            .Setup(service => service.FindContactItemIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["contact-b", "contact-a", "contact-b", ""]);

        harness.ContentManager
            .Setup(manager => manager.NewAsync("CallSubject"))
            .ReturnsAsync(new ContentItem { ContentType = "CallSubject" });

        var activity = new OmnichannelActivity { ItemId = "act1" };
        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);

        harness.QueueManager
            .Setup(manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ActivityQueue
                {
                    ItemId = "q1",
                    Enabled = true,
                    InboundChannelEndpointId = "ep1",
                },
            ]);

        harness.QueueService
            .Setup(manager => manager.EnqueueAsync("act1", "q1", It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueueItem
            {
                ItemId = "qi1",
                ActivityItemId = "act1",
                QueueId = "q1",
            });

        harness.AssignmentService
            .Setup(manager => manager.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActivityReservation
            {
                ItemId = "r1",
                AgentId = "a1",
                ActivityItemId = "act1",
                QueueId = "q1",
            });

        harness.AgentManager
            .Setup(manager => manager.FindByIdAsync("a1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentProfile
            {
                ItemId = "a1",
                UserId = "u1",
            });

        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction { ItemId = "int1" });

        harness.InteractionManager
            .Setup(manager => manager.FindByActivityIdAsync("act1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction { ItemId = "int1" });

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Routed, result.Reason);
        Assert.False(result.Queued);
        Assert.Equal("u1", result.AgentUserId);
        Assert.Equal("act1", result.ActivityItemId);
        Assert.Equal("q1", result.QueueId);
        Assert.Null(activity.ContactContentItemId);
        Assert.Null(activity.ContactContentType);
        Assert.Equal(ContactResolutionStatus.Ambiguous, activity.ContactResolutionStatus);
        Assert.Equal(new[] { "contact-a", "contact-b" }, activity.ContactResolutionCandidates);
        Assert.Equal(ActivityKind.Call, activity.Kind);
        Assert.Equal(ActivitySources.Inbound, activity.Source);
        Assert.Equal("CallSubject", activity.SubjectContentType);
        Assert.Equal(ActivityAssignmentStatus.Available, activity.AssignmentStatus);
        Assert.NotNull(activity.Subject);

        harness.ActivityManager.Verify(
            manager => manager.CreateAsync(
                It.Is<OmnichannelActivity>(persistedActivity =>
                    ReferenceEquals(persistedActivity, activity) &&
                    persistedActivity.ContactContentItemId == null &&
                    persistedActivity.ContactContentType == null &&
                    persistedActivity.ContactResolutionStatus == ContactResolutionStatus.Ambiguous)),
            Times.Once);

        harness.ContentManager.Verify(
            manager => manager.GetAsync("contact-a", It.IsAny<VersionOptions>()),
            Times.Never);
        harness.ContentManager.Verify(
            manager => manager.GetAsync("contact-b", It.IsAny<VersionOptions>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenSingleContactMatches_RecordsResolvedContact()
    {
        // Arrange
        var harness = new Harness();

        harness.ChannelEndpointManager
            .Setup(manager => manager.GetByServiceAddressAsync(
                "Phone",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<OmnichannelChannelEndpoint>(
                new OmnichannelChannelEndpoint
                {
                    ItemId = "ep1",
                    Channel = "Phone",
                    Value = "+15553334444",
                }));

        harness.SubjectFlowSettingsService
            .Setup(service => service.GetConfiguredFlowSettingsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new SubjectFlowSettings
                {
                    Channel = "Phone",
                    ChannelEndpointId = "ep1",
                    SubjectContentType = "CallSubject",
                },
            ]);

        harness.ContactLookup
            .Setup(service => service.FindContactItemIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["contact-a"]);

        harness.ContentManager
            .Setup(manager => manager.GetAsync("contact-a", It.IsAny<VersionOptions>()))
            .ReturnsAsync(new ContentItem
            {
                ContentItemId = "contact-a",
                ContentType = "Customer",
            });

        harness.ContentManager
            .Setup(manager => manager.NewAsync("CallSubject"))
            .ReturnsAsync(new ContentItem { ContentType = "CallSubject" });

        var activity = new OmnichannelActivity { ItemId = "act1" };
        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);

        harness.QueueManager
            .Setup(manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction { ItemId = "int1" });

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.Equal("contact-a", activity.ContactContentItemId);
        Assert.Equal("Customer", activity.ContactContentType);
        Assert.Equal(ContactResolutionStatus.Resolved, activity.ContactResolutionStatus);
        harness.ActivityManager.Verify(
            manager => manager.CreateAsync(
                It.Is<OmnichannelActivity>(persistedActivity =>
                    ReferenceEquals(persistedActivity, activity) &&
                    persistedActivity.ContactContentItemId == "contact-a" &&
                    persistedActivity.ContactContentType == "Customer" &&
                    persistedActivity.ContactResolutionStatus == ContactResolutionStatus.Resolved)),
            Times.Once);
        harness.ContentManager.Verify(
            manager => manager.GetAsync("contact-a", It.IsAny<VersionOptions>()),
            Times.Once);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenNoContactsMatch_RecordsUnresolvedContact()
    {
        // Arrange
        var harness = new Harness();

        harness.ChannelEndpointManager
            .Setup(manager => manager.GetByServiceAddressAsync(
                "Phone",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<OmnichannelChannelEndpoint>(
                new OmnichannelChannelEndpoint
                {
                    ItemId = "ep1",
                    Channel = "Phone",
                    Value = "+15553334444",
                }));

        harness.SubjectFlowSettingsService
            .Setup(service => service.GetConfiguredFlowSettingsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new SubjectFlowSettings
                {
                    Channel = "Phone",
                    ChannelEndpointId = "ep1",
                    SubjectContentType = "CallSubject",
                },
            ]);

        harness.ContactLookup
            .Setup(service => service.FindContactItemIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        harness.ContentManager
            .Setup(manager => manager.NewAsync("CallSubject"))
            .ReturnsAsync(new ContentItem { ContentType = "CallSubject" });

        var activity = new OmnichannelActivity { ItemId = "act1" };
        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);

        harness.QueueManager
            .Setup(manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction { ItemId = "int1" });

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.Null(activity.ContactContentItemId);
        Assert.Null(activity.ContactContentType);
        Assert.Equal(ContactResolutionStatus.Unresolved, activity.ContactResolutionStatus);
        harness.ActivityManager.Verify(
            manager => manager.CreateAsync(
                It.Is<OmnichannelActivity>(persistedActivity =>
                    ReferenceEquals(persistedActivity, activity) &&
                    persistedActivity.ContactContentItemId == null &&
                    persistedActivity.ContactContentType == null &&
                    persistedActivity.ContactResolutionStatus == ContactResolutionStatus.Unresolved)),
            Times.Once);
        harness.ContentManager.Verify(
            manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenNoQueueResolved_DoesNotRoute()
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();
        var activity = new OmnichannelActivity { ItemId = "act1" };
        var interaction = new Interaction { ItemId = "int1" };

        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);
        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);

        harness.QueueManager
            .Setup(m => m.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent { ProviderName = "TestProvider", ProviderCallId = "call-1", FromAddress = "+15551112222", ToAddress = "+15553334444" },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.False(result.Queued);
        Assert.Null(result.QueueId);
        Assert.Equal("int1", result.InteractionId);
        Assert.Equal("inbound_queue_unavailable", result.ReasonCode);
        Assert.Equal(ActivityStatus.Failed, activity.Status);
        Assert.Equal(ActivityAssignmentStatus.Released, activity.AssignmentStatus);
        Assert.Equal("inbound_queue_unavailable", activity.TerminalReasonCode);
        Assert.Equal(_now, activity.CompletedUtc);
        Assert.Equal(InteractionStatus.Ringing, interaction.Status);
        Assert.Null(interaction.EndedUtc);
        Assert.Equal("inbound_queue_unavailable", interaction.TechnicalMetadata["routing_terminal_reason"]);
        Assert.True(interaction.TechnicalMetadata.ContainsKey(ContactCenterConstants.CommandMetadata.CommandId));
        harness.ActivityManager.Verify(
            manager => manager.UpdateAsync(
                activity,
                It.IsAny<JsonNode>(),
                It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        harness.InteractionManager.Verify(
            manager => manager.UpdateAsync(
                interaction,
                It.IsAny<JsonNode>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
        harness.QueueService.Verify(
            queueService => queueService.EnqueueAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<InteractionPriority?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        harness.ProviderCommandStateService.Verify(
            service => service.RegisterAsync(
                It.Is<ProviderCommandRegistration>(registration =>
                    registration.ProviderName == "TestProvider" &&
                    registration.CommandType == ProviderCommandType.Reject &&
                    registration.ActivityItemId == "act1" &&
                    registration.InteractionId == "int1" &&
                    !registration.RemoveReservationFromQueueOnFailure &&
                    registration.RequestPayload.Contains("\"ProviderCallId\":\"call-1\"") &&
                    registration.RequestPayload.Contains("\"ReofferOnFailure\":false") &&
                    registration.RequestPayload.Contains("\"reasonCode\":\"inbound_queue_unavailable\"")),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.NotNull(harness.ScopeExecutor.ScheduledOperation);
        await harness.ScopeExecutor.ScheduledOperation();
        harness.ProviderCommandProcessor.Verify(
            processor => processor.DispatchAsync(
                Assert.IsType<string>(interaction.TechnicalMetadata[ContactCenterConstants.CommandMetadata.CommandId]),
                CancellationToken.None),
            Times.Once);
        harness.OfferSynchronizationService.Verify(
            service => service.ReconcileEndedOfferAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenEntryPointRoutesToAnAIAgent_HandsTheCallToTheAIWithoutAnInteraction()
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();
        var activity = new OmnichannelActivity { ItemId = "act1" };
        var answerer = new Mock<IInboundAIVoiceAnswerer>();
        answerer.SetupGet(candidate => candidate.ProviderName).Returns("TestProvider");
        harness.AIVoiceAnswerers.Add(answerer.Object);

        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);
        harness.EntryPointResolver
            .Setup(resolver => resolver.ResolveAsync("+15553334444", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntryPointRoutingPlan
            {
                EntryPoint = new ContactCenterEntryPoint { ItemId = "front-desk", WelcomeMessage = "Hello" },
                IsOpen = true,
                RouteToAIAgent = true,
                TargetAIProfileId = "front-desk-profile",
            });

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Routed);
        Assert.False(result.Queued);
        Assert.Equal("ai_agent", result.ReasonCode);
        Assert.Equal("act1", result.ActivityItemId);
        Assert.Null(result.InteractionId);

        // The activity is the AI's: automated, with the entry point's profile, waiting for the answer it starts on.
        Assert.Equal(ActivityInteractionType.Automated, activity.InteractionType);
        Assert.Equal("front-desk-profile", activity.AIProfileId);
        Assert.Equal(ActivityStatus.AwaitingCustomerAnswer, activity.Status);
        Assert.Equal("+15551112222", activity.PreferredDestination);

        // Nobody's work until the AI hands the caller over: no interaction, no queue, no welcome message.
        harness.InteractionManager.Verify(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
        harness.QueueService.Verify(
            queueService => queueService.EnqueueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        harness.IvrRouter.Verify(router => router.AnnounceAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        // The call is answered only once the routing has committed, so the activity exists when the answer is reported.
        harness.AIVoiceDispatcher.Verify(dispatcher => dispatcher.AnswerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.NotNull(harness.ScopeExecutor.ScheduledOperation);
        await harness.ScopeExecutor.ScheduledOperation();
        harness.AIVoiceDispatcher.Verify(dispatcher => dispatcher.AnswerAsync("TestProvider", "call-1", "act1", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenNoAIAgentCanAnswerTheProvidersCalls_RefusesTheCall()
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();
        var activity = new OmnichannelActivity { ItemId = "act1" };
        var interaction = new Interaction { ItemId = "int1" };

        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);
        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);
        harness.EntryPointResolver
            .Setup(resolver => resolver.ResolveAsync("+15553334444", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntryPointRoutingPlan
            {
                EntryPoint = new ContactCenterEntryPoint { ItemId = "front-desk" },
                IsOpen = true,
                RouteToAIAgent = true,
                TargetAIProfileId = "front-desk-profile",
            });

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.Equal("ai_agent_unavailable", result.ReasonCode);
        Assert.Equal(ActivityStatus.Failed, activity.Status);
        Assert.Equal(ActivityInteractionType.Manual, activity.InteractionType);
        harness.ProviderCommandStateService.Verify(
            commands => commands.RegisterAsync(
                It.Is<ProviderCommandRegistration>(registration => registration.CommandType == ProviderCommandType.Reject),
                It.IsAny<CancellationToken>()),
            Times.Once);
        harness.AIVoiceDispatcher.Verify(dispatcher => dispatcher.AnswerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(EntryPointClosedAction.Voicemail, ActivityStatus.Completed, ProviderCommandType.SendToVoicemail, "entry_point_closed_voicemail")]
    [InlineData(EntryPointClosedAction.Reject, ActivityStatus.Cancelled, ProviderCommandType.Reject, "entry_point_closed_reject")]
    public async Task HandleInboundAsync_WhenEntryPointIsClosed_TerminalizesWithoutQueueing(
        EntryPointClosedAction closedAction,
        ActivityStatus expectedActivityStatus,
        ProviderCommandType expectedCommandType,
        string expectedReasonCode)
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();
        var activity = new OmnichannelActivity { ItemId = "act1" };
        var interaction = new Interaction { ItemId = "int1" };

        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);
        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);
        harness.EntryPointResolver
            .Setup(resolver => resolver.ResolveAsync("+15553334444", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntryPointRoutingPlan
            {
                EntryPoint = new ContactCenterEntryPoint
                {
                    ItemId = "entry-point-1",
                    ClosedAction = closedAction,
                },
                ClosedAction = closedAction,
                IsOpen = false,
                ShouldQueue = false,
            });

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.False(result.Queued);
        Assert.Null(result.QueueId);
        Assert.Equal(expectedReasonCode, result.ReasonCode);
        Assert.Equal(expectedActivityStatus, activity.Status);
        Assert.Equal(ActivityAssignmentStatus.Released, activity.AssignmentStatus);
        Assert.Equal(expectedReasonCode, activity.TerminalReasonCode);
        Assert.Equal(_now, activity.CompletedUtc);
        Assert.Equal(InteractionStatus.Ringing, interaction.Status);
        Assert.Null(interaction.QueueId);
        Assert.Null(interaction.EndedUtc);
        Assert.Equal(expectedReasonCode, interaction.TechnicalMetadata["routing_terminal_reason"]);
        Assert.True(interaction.TechnicalMetadata.ContainsKey(ContactCenterConstants.CommandMetadata.CommandId));
        harness.ActivityManager.Verify(
            manager => manager.UpdateAsync(
                activity,
                It.IsAny<JsonNode>(),
                It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        harness.InteractionManager.Verify(
            manager => manager.UpdateAsync(
                interaction,
                It.IsAny<JsonNode>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
        harness.QueueManager.Verify(
            manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>()),
            Times.Never);
        harness.QueueService.Verify(
            queueService => queueService.EnqueueAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<InteractionPriority?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        harness.AssignmentService.Verify(
            assignmentService => assignmentService.AssignNextAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        harness.ProviderCommandStateService.Verify(
            service => service.RegisterAsync(
                It.Is<ProviderCommandRegistration>(registration =>
                    registration.ProviderName == "TestProvider" &&
                    registration.CommandType == expectedCommandType &&
                    registration.ActivityItemId == "act1" &&
                    registration.InteractionId == "int1" &&
                    !registration.RemoveReservationFromQueueOnFailure &&
                    registration.RequestPayload.Contains("\"ProviderCallId\":\"call-1\"") &&
                    registration.RequestPayload.Contains("\"ReofferOnFailure\":false") &&
                    registration.RequestPayload.Contains($"\"reasonCode\":\"{expectedReasonCode}\"")),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.NotNull(harness.ScopeExecutor.ScheduledOperation);
        await harness.ScopeExecutor.ScheduledOperation();
        harness.ProviderCommandProcessor.Verify(
            processor => processor.DispatchAsync(
                Assert.IsType<string>(interaction.TechnicalMetadata[ContactCenterConstants.CommandMetadata.CommandId]),
                CancellationToken.None),
            Times.Once);
    }

    [Theory]
    [InlineData(true, "target_queue_missing")]
    [InlineData(false, "target_queue_disabled")]
    public async Task HandleInboundAsync_WhenEntryPointQueueIsUnavailable_FailsWithoutQueueing(
        bool queueMissing,
        string expectedReasonCode)
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();
        var activity = new OmnichannelActivity { ItemId = "act1" };
        var interaction = new Interaction { ItemId = "int1" };

        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);
        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);
        harness.EntryPointResolver
            .Setup(resolver => resolver.ResolveAsync("+15553334444", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntryPointRoutingPlan
            {
                EntryPoint = new ContactCenterEntryPoint
                {
                    ItemId = "entry-point-1",
                    TargetQueueId = "queue-1",
                },
                IsOpen = true,
                ShouldQueue = true,
                TargetQueueId = "queue-1",
            });
        harness.QueueManager
            .Setup(manager => manager.FindByIdAsync("queue-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(queueMissing
                ? null
                : new ActivityQueue
                {
                    ItemId = "queue-1",
                    Enabled = false,
                });

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.False(result.Queued);
        Assert.Null(result.QueueId);
        Assert.Equal(expectedReasonCode, result.ReasonCode);
        Assert.Equal(ActivityStatus.Failed, activity.Status);
        Assert.Equal(ActivityAssignmentStatus.Released, activity.AssignmentStatus);
        Assert.Equal(expectedReasonCode, activity.TerminalReasonCode);
        Assert.Equal(_now, activity.CompletedUtc);
        Assert.Equal(InteractionStatus.Ringing, interaction.Status);
        Assert.Null(interaction.QueueId);
        Assert.Null(interaction.EndedUtc);
        Assert.Equal(expectedReasonCode, interaction.TechnicalMetadata["routing_terminal_reason"]);
        Assert.True(interaction.TechnicalMetadata.ContainsKey(ContactCenterConstants.CommandMetadata.CommandId));
        harness.ActivityManager.Verify(
            manager => manager.UpdateAsync(
                activity,
                It.IsAny<JsonNode>(),
                It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        harness.InteractionManager.Verify(
            manager => manager.UpdateAsync(
                interaction,
                It.IsAny<JsonNode>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
        harness.QueueService.Verify(
            queueService => queueService.EnqueueAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<InteractionPriority?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        harness.AssignmentService.Verify(
            assignmentService => assignmentService.AssignNextAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        harness.ProviderCommandStateService.Verify(
            service => service.RegisterAsync(
                It.Is<ProviderCommandRegistration>(registration =>
                    registration.ProviderName == "TestProvider" &&
                    registration.CommandType == ProviderCommandType.Reject &&
                    registration.ActivityItemId == "act1" &&
                    registration.InteractionId == "int1" &&
                    !registration.RemoveReservationFromQueueOnFailure &&
                    registration.RequestPayload.Contains("\"ProviderCallId\":\"call-1\"") &&
                    registration.RequestPayload.Contains("\"ReofferOnFailure\":false") &&
                    registration.RequestPayload.Contains($"\"reasonCode\":\"{expectedReasonCode}\"")),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.NotNull(harness.ScopeExecutor.ScheduledOperation);
        await harness.ScopeExecutor.ScheduledOperation();
        harness.ProviderCommandProcessor.Verify(
            processor => processor.DispatchAsync(
                Assert.IsType<string>(interaction.TechnicalMetadata[ContactCenterConstants.CommandMetadata.CommandId]),
                CancellationToken.None),
            Times.Once);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenNoAgentAvailable_QueuesWithoutOffering()
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();

        harness.QueueManager
            .Setup(m => m.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ActivityQueue { ItemId = "q1", Enabled = true }]);

        harness.QueueService
            .Setup(m => m.EnqueueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueueItem { ItemId = "qi1" });

        harness.AssignmentService
            .Setup(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ActivityReservation)null);

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent { ProviderName = "TestProvider", ProviderCallId = "call-1", FromAddress = "+15551112222", ToAddress = "+15553334444" },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.True(result.Queued);
        Assert.Equal("q1", result.QueueId);
        Assert.Equal("The call is waiting in the queue for the next eligible agent.", result.Reason);
        harness.OfferSynchronizationService.Verify(
            service => service.ReconcileEndedOfferAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenProviderCallIsAlreadyTracked_ReturnsExistingInteractionWithoutDuplicatingWork()
    {
        // Arrange
        var harness = new Harness();
        harness.InteractionManager
            .Setup(manager => manager.FindByProviderInteractionIdAsync("TestProvider", "call-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction
            {
                ItemId = "interaction-1",
                ActivityItemId = "activity-1",
                ProviderInteractionId = "call-1",
                QueueId = "queue-1",
                TechnicalMetadata = new Dictionary<string, object>
                {
                    ["routing_terminal_reason"] = "entry_point_closed_reject",
                },
            });
        harness.QueueItemManager
            .Setup(manager => manager.FindByActivityIdAsync("activity-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueueItem
            {
                ActivityItemId = "activity-1",
                QueueId = "queue-1",
            }.RestorePersistedStatus(QueueItemStatus.Removed));
        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent
            {
                ProviderName = "TestProvider",
                ProviderCallId = "call-1",
                FromAddress = "+15551112222",
                ToAddress = "+15553334444",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.False(result.Queued);
        Assert.Equal("activity-1", result.ActivityItemId);
        Assert.Equal("interaction-1", result.InteractionId);
        Assert.Equal("entry_point_closed_reject", result.ReasonCode);
        harness.ActivityManager.Verify(
            manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()),
            Times.Never);
        harness.InteractionManager.Verify(
            manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()),
            Times.Never);
        harness.QueueService.Verify(
            service => service.EnqueueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        harness.ProviderCommandStateService.Verify(
            service => service.RegisterAsync(
                It.IsAny<ProviderCommandRegistration>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenEndpointSpecificQueueExists_PrefersItOverGenericQueue()
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();

        harness.ChannelEndpointManager
            .Setup(m => m.GetByServiceAddressAsync(It.IsAny<string>(), "+15553334444", It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<OmnichannelChannelEndpoint>(new OmnichannelChannelEndpoint { ItemId = "ep1", Channel = "Phone", Value = "+15553334444" }));

        harness.QueueManager
            .Setup(m => m.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ActivityQueue { ItemId = "q-generic", Enabled = true },
                new ActivityQueue { ItemId = "q-endpoint", Enabled = true, InboundChannelEndpointId = "ep1" },
            ]);

        harness.QueueService
            .Setup(m => m.EnqueueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueueItem { ItemId = "qi1" });

        harness.AssignmentService
            .Setup(m => m.AssignNextAsync("q-endpoint", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ActivityReservation)null);

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent { ProviderName = "TestProvider", ProviderCallId = "call-1", FromAddress = "+15551112222", ToAddress = "+15553334444" },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("q-endpoint", result.QueueId);
        harness.QueueService.Verify(m => m.EnqueueAsync("act1", "q-endpoint", It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()), Times.Once);
        harness.QueueService.Verify(m => m.EnqueueAsync("act1", "q-generic", It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OfferNextAsync_ReclaimsDueReservationsBeforeSelectingAnAgent()
    {
        // Arrange
        var harness = new Harness();
        var callOrder = new List<string>();
        harness.ReservationReclaimer
            .Setup(m => m.ReclaimDueAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0)
            .Callback(() => callOrder.Add("reclaim"));
        harness.AssignmentService
            .Setup(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ActivityReservation)null)
            .Callback(() => callOrder.Add("assign"));

        var service = harness.CreateService();

        // Act
        var agentUserId = await service.OfferNextAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(agentUserId);
        harness.ReservationReclaimer.Verify(m => m.ReclaimDueAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(["reclaim", "assign"], callOrder);
    }

    [Fact]
    public async Task OfferNextAsync_WhenReservationReclaimFails_StillOffers()
    {
        // Arrange
        var harness = new Harness();
        harness.ReservationReclaimer
            .Setup(m => m.ReclaimDueAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("transient reclaim failure"));
        harness.AssignmentService
            .Setup(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ActivityReservation)null);

        var service = harness.CreateService();

        // Act
        var agentUserId = await service.OfferNextAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(agentUserId);
        harness.AssignmentService.Verify(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OfferNextAsync_WhenReservedAgentCannotBeLoaded_ReleasesReservation()
    {
        // Arrange
        var harness = new Harness();
        harness.AssignmentService
            .Setup(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActivityReservation { ItemId = "r1", AgentId = "a1", ActivityItemId = "act1", QueueId = "q1" });

        harness.AgentManager
            .Setup(m => m.FindByIdAsync("a1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((AgentProfile)null);

        var service = harness.CreateService();

        // Act
        var agentUserId = await service.OfferNextAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(agentUserId);
        harness.ReservationService.Verify(s => s.RejectAsync("r1", It.IsAny<CancellationToken>()), Times.Once);
        harness.OfferSynchronizationService.Verify(
            service => service.ReconcileEndedOfferAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task OfferNextAsync_WhenPreviewDialActivityHasNoInteraction_PreservesReservation()
    {
        // Arrange
        var harness = new Harness();
        harness.AssignmentService
            .Setup(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActivityReservation
            {
                ItemId = "r1",
                AgentId = "a1",
                ActivityItemId = "act1",
                QueueId = "q1",
            });
        harness.AgentManager
            .Setup(m => m.FindByIdAsync("a1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentProfile
            {
                ItemId = "a1",
                UserId = "u1",
            });
        harness.InteractionManager
            .Setup(m => m.FindByActivityIdAsync("act1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Interaction)null);
        harness.ActivityManager
            .Setup(m => m.FindByIdAsync("act1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelActivity
            {
                ItemId = "act1",
                Source = ActivitySources.PreviewDial,
            });

        var service = harness.CreateService();

        // Act
        var agentUserId = await service.OfferNextAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(agentUserId);
        harness.ReservationService.Verify(
            service => service.RejectAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        harness.OfferSynchronizationService.Verify(
            service => service.ReconcileEndedOfferAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task OfferNextAsync_WhenAutomatedDialerActivityHasNoInteraction_ReleasesReservation()
    {
        // Arrange
        var harness = new Harness();
        harness.AssignmentService
            .Setup(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActivityReservation
            {
                ItemId = "r1",
                AgentId = "a1",
                ActivityItemId = "act1",
                QueueId = "q1",
            });
        harness.AgentManager
            .Setup(m => m.FindByIdAsync("a1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentProfile
            {
                ItemId = "a1",
                UserId = "u1",
            });
        harness.InteractionManager
            .Setup(m => m.FindByActivityIdAsync("act1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Interaction)null);
        harness.ActivityManager
            .Setup(m => m.FindByIdAsync("act1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelActivity
            {
                ItemId = "act1",
                Source = ActivitySources.PowerDial,
            });

        var service = harness.CreateService();

        // Act
        var agentUserId = await service.OfferNextAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(agentUserId);
        harness.ReservationService.Verify(
            service => service.RejectAsync("r1", It.IsAny<CancellationToken>()),
            Times.Once);
        harness.OfferSynchronizationService.Verify(
            service => service.ReconcileEndedOfferAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task OfferNextAsync_WhenQueuedCallNoLongerExistsOnProvider_RemovesItAndOffersNextCall()
    {
        // Arrange
        var harness = new Harness();

        harness.AssignmentService
            .SetupSequence(m => m.AssignNextAsync("q1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActivityReservation { ItemId = "r-dead", AgentId = "a-dead", ActivityItemId = "act-dead", QueueId = "q1" })
            .ReturnsAsync(new ActivityReservation { ItemId = "r-live", AgentId = "a-live", ActivityItemId = "act-live", QueueId = "q1" });

        harness.AgentManager
            .Setup(m => m.FindByIdAsync("a-dead", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentProfile { ItemId = "a-dead", UserId = "user-dead" });

        harness.AgentManager
            .Setup(m => m.FindByIdAsync("a-live", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentProfile { ItemId = "a-live", UserId = "user-live" });

        harness.InteractionManager
            .Setup(m => m.FindByActivityIdAsync("act-dead", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction
            {
                ItemId = "int-dead",
                ActivityItemId = "act-dead",
                ProviderInteractionId = "call-dead",
            }.RestorePersistedStatus(InteractionStatus.Ended));

        harness.InteractionManager
            .Setup(m => m.FindByActivityIdAsync("act-live", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction
            {
                ItemId = "int-live",
                ActivityItemId = "act-live",
                ProviderInteractionId = "call-live",
            }.RestorePersistedStatus(InteractionStatus.Ringing));

        var service = harness.CreateService();

        // Act
        var agentUserId = await service.OfferNextAsync("q1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("user-live", agentUserId);
        harness.OfferSynchronizationService.Verify(s => s.ReconcileEndedOfferAsync("int-dead", It.IsAny<CancellationToken>()), Times.Once);
        harness.OfferSynchronizationService.Verify(
            s => s.ReconcileEndedOfferAsync("int-live", It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenQueueIsFullAndConfiguredForVoicemail_SendsTheCallerToVoicemailInsteadOfQueueing()
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();

        var activity = new OmnichannelActivity { ItemId = "act1" };
        var interaction = new Interaction { ItemId = "int1" };

        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);
        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);

        var queue = new ActivityQueue { ItemId = "q1", Enabled = true, MaxQueueSize = 5, QueueFullAction = QueueMaxWaitAction.Voicemail };
        harness.QueueManager
            .Setup(manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([queue]);

        harness.QueueLimitService
            .Setup(service => service.AdmitAsync(queue, It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueueAdmissionDecision.SendToVoicemail());

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent { ProviderName = "TestProvider", ProviderCallId = "call-1", FromAddress = "+15551112222", ToAddress = "+15553334444" },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Routed);
        Assert.False(result.Queued);
        Assert.Equal(ContactCenterConstants.QueueLimits.QueueFullVoicemailReasonCode, result.ReasonCode);
        Assert.Equal(ActivityStatus.Completed, activity.Status);
        Assert.Equal(ContactCenterConstants.QueueLimits.QueueFullVoicemailReasonCode, activity.TerminalReasonCode);
        harness.QueueService.Verify(
            queueService => queueService.EnqueueAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<InteractionPriority?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        harness.ProviderCommandStateService.Verify(
            commands => commands.RegisterAsync(
                It.Is<ProviderCommandRegistration>(registration =>
                    registration.CommandType == ProviderCommandType.SendToVoicemail &&
                    registration.ActivityItemId == "act1" &&
                    registration.RequestPayload.Contains("\"reasonCode\":\"queue_full_voicemail\"")),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task HandleInboundAsync_WhenQueueIsFullAndConfiguredToOverflow_QueuesTheCallerInTheOverflowQueue()
    {
        // Arrange
        var harness = new Harness();
        harness.SetupNoContext();

        var activity = new OmnichannelActivity { ItemId = "act1" };
        var interaction = new Interaction { ItemId = "int1" };

        harness.ActivityManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);
        harness.InteractionManager
            .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);

        var queue = new ActivityQueue { ItemId = "q1", Enabled = true, MaxQueueSize = 5, QueueFullAction = QueueMaxWaitAction.Overflow };
        harness.QueueManager
            .Setup(manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([queue]);

        harness.QueueLimitService
            .Setup(service => service.AdmitAsync(queue, It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueueAdmissionDecision.Overflow("q-overflow"));

        harness.QueueService
            .Setup(queueService => queueService.EnqueueAsync("act1", "q-overflow", It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueueItem { ItemId = "qi1", ActivityItemId = "act1", QueueId = "q-overflow" });

        harness.AssignmentService
            .Setup(assignment => assignment.AssignNextAsync("q-overflow", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ActivityReservation)null);

        var service = harness.CreateService();

        // Act
        var result = await service.HandleInboundAsync(
            new InboundVoiceEvent { ProviderName = "TestProvider", ProviderCallId = "call-1", FromAddress = "+15551112222", ToAddress = "+15553334444" },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Queued, result.Reason);
        Assert.False(result.Routed);
        Assert.Equal("q-overflow", result.QueueId);
        Assert.Equal("q-overflow", interaction.QueueId);
        harness.QueueService.Verify(
            queueService => queueService.EnqueueAsync("act1", "q-overflow", It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        harness.QueueService.Verify(
            queueService => queueService.EnqueueAsync("act1", "q1", It.IsAny<InteractionPriority?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private sealed class Harness
    {
        public Mock<IOmnichannelChannelEndpointManager> ChannelEndpointManager { get; } = new();

        public Mock<ISubjectFlowSettingsService> SubjectFlowSettingsService { get; } = new();

        public Mock<IOmnichannelActivityManager> ActivityManager { get; } = new();

        public Dictionary<string, OmnichannelActivity> Activities { get; } = new(StringComparer.Ordinal);

        public Mock<IContentManager> ContentManager { get; } = new();

        public Mock<IInteractionManager> InteractionManager { get; } = new();

        public Mock<IActivityQueueManager> QueueManager { get; } = new();

        public Mock<IQueueItemManager> QueueItemManager { get; } = new();

        public Mock<IActivityQueueService> QueueService { get; } = new();

        public Mock<IQueueLimitService> QueueLimitService { get; } = new();

        public Mock<IActivityAssignmentService> AssignmentService { get; } = new();

        public Mock<IActivityReservationService> ReservationService { get; } = new();

        public Mock<IActivityReservationReclaimer> ReservationReclaimer { get; } = new();

        public Mock<IAgentProfileManager> AgentManager { get; } = new();

        public Mock<IInboundContactLookup> ContactLookup { get; } = new() { CallBase = true };

        public Mock<IContactCenterVoiceProviderResolver> VoiceProviderResolver { get; } = new();

        public Mock<IEntryPointResolver> EntryPointResolver { get; } = new();

        public Mock<IProviderVoiceOfferSynchronizationService> OfferSynchronizationService { get; } = new();

        public Mock<IProviderCommandStateService> ProviderCommandStateService { get; } = new();

        public RecordingContactCenterAuditRecorder AuditRecorder { get; } = new();

        public Mock<IProviderCommandProcessor> ProviderCommandProcessor { get; } = new();

        public Mock<IDistributedLock> DistributedLock { get; } = new();

        public Mock<IIvrCallRouter> IvrRouter { get; } = new();

        public TestContactCenterScopeExecutor ScopeExecutor { get; }

        public List<IInboundAIVoiceAnswerer> AIVoiceAnswerers { get; } = [];

        public List<IRecordingDisclosureProvider> DisclosureProviders { get; } = [];

        public Mock<CrestApps.OrchardCore.Omnichannel.Core.Services.IOmnichannelAIConversationStarting> ConversationStarting { get; } = new();

        public Mock<IInboundAIVoiceAnswererDispatcher> AIVoiceDispatcher { get; } = new();

        public Harness()
        {
            var services = new ServiceCollection();
            services.AddSingleton(ProviderCommandProcessor.Object);
            services.AddSingleton(IvrRouter.Object);
            services.AddSingleton(AIVoiceDispatcher.Object);
            ScopeExecutor = new TestContactCenterScopeExecutor(services.BuildServiceProvider())
            {
                ScheduleAfterCommitResult = true,
            };

            DistributedLock
                .Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
                .ReturnsAsync((null, true));

            // Queues admit everybody unless a test says otherwise; a size limit is the exception, not the rule.
            QueueLimitService
                .Setup(service => service.AdmitAsync(It.IsAny<ActivityQueue>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((ActivityQueue queue, CancellationToken _) => QueueAdmissionDecision.Admit(queue.ItemId));

            // Routing owns assignment state in its own document and reconciles the activity afterwards, so the
            // activity has to be resolvable by identifier for the reconciliation to reach the object the test holds.
            ActivityManager
                .Setup(m => m.CreateAsync(It.IsAny<OmnichannelActivity>(), It.IsAny<CancellationToken>()))
                .Callback<OmnichannelActivity, CancellationToken>((activity, _) => Activities[activity.ItemId] = activity)
                .Returns(ValueTask.CompletedTask);

            ActivityManager
                .Setup(m => m.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string itemId, CancellationToken _) =>
                    Activities.TryGetValue(itemId, out var activity) ? activity : null);
        }

        public void SetupNoContext()
        {
            ChannelEndpointManager
                .Setup(m => m.GetByServiceAddressAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(new ValueTask<OmnichannelChannelEndpoint>((OmnichannelChannelEndpoint)null));

            SubjectFlowSettingsService
                .Setup(m => m.GetConfiguredFlowSettingsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync([]);

            ContactLookup
                .Setup(m => m.FindContactItemIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([]);

            ActivityManager
                .Setup(m => m.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OmnichannelActivity { ItemId = "act1" });

            InteractionManager
                .Setup(m => m.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Interaction { ItemId = "int1" });
        }

        public VoiceContactCenterCallRouter CreateService()
        {
            var clock = new Mock<IClock>();
            clock.SetupGet(c => c.UtcNow).Returns(_now);

            var workManager = new TestContactCenterFeatureWorkManager();

            var offerService = new VoiceQueueOfferService(
                AssignmentService.Object,
                ReservationService.Object,
                ReservationReclaimer.Object,
                AgentManager.Object,
                InteractionManager.Object,
                ActivityManager.Object,
                new NullDialerProfileReader(),
                Mock.Of<IServiceProvider>(),
                OfferSynchronizationService.Object,
                workManager,
                AuditRecorder,
                NullLogger<VoiceQueueOfferService>.Instance);

            var inboundProcessor = new InboundVoiceCallProcessor(
                ChannelEndpointManager.Object,
                SubjectFlowSettingsService.Object,
                ActivityManager.Object,
                new FakeContactCenterWorkStateService(ActivityManager.Object),
                new FakeContactCenterActivityWriter(ActivityManager.Object),
                ContentManager.Object,
                InteractionManager.Object,
                QueueManager.Object,
                QueueItemManager.Object,
                QueueService.Object,
                QueueLimitService.Object,
                ContactLookup.Object,
                // The real chain over the test's resolver, so the processor exercises the chaining rather
                // than a single resolver handed straight to it.
                new EntryPointResolverChain([EntryPointResolver.Object]),
                ProviderCommandStateService.Object,
                offerService,
                DistributedLock.Object,
                ScopeExecutor,
                workManager,
                AuditRecorder,
                new InboundPriorityResolver([], NullLogger<InboundPriorityResolver>.Instance),
                AIVoiceAnswerers,
                DisclosureProviders,
                ConversationStarting.Object,
                new Mock<global::YesSql.ISession> { DefaultValue = DefaultValue.Mock }.Object,
                clock.Object,
                Options.Create(new ContactCenterCoordinationOptions()),
                NullLogger<InboundVoiceCallProcessor>.Instance);

            return new VoiceContactCenterCallRouter(
                VoiceProviderResolver.Object,
                inboundProcessor,
                offerService,
                workManager,
                TestOutbound.Allowing.Legs,
                TestOutbound.Allowing.Describer);
        }
    }
}
