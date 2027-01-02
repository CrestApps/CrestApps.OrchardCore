using System.Text.Json;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Automation;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Tools;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Json;
using OrchardCore.Locking;
using YesSql;
using static CrestApps.OrchardCore.Tests.Omnichannel.Automation.AutomatedActivityScanHarness;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Automation;

/// <summary>
/// What an automated messaging conversation sends when the model calls the transfer tool, the one tool it is offered. The
/// response then holds every round: the call, often with no text or with a remark, the tool's result, and the answer last.
/// </summary>
public sealed class AutomatedConversationToolAnswerTests
{
    private const string BridgeLine = "Thanks! I'm connecting you with a specialist who will continue from here.";

    [Theory]
    [InlineData(null)]
    [InlineData("One second.")]
    public async Task ATransfer_SendsTheAnswerThatFollowsTheTool_AndHandsTheConversationOver(string remark)
    {
        // Arrange
        var harness = new Harness
        {
            ToolCall = Transfer(remark, "I'm connecting you with Ann's team."),
        };

        // Act
        await harness.ReceiveAsync("Can I talk to a person?");

        // Assert
        Assert.Equal(["I'm connecting you with Ann's team."], harness.Sent);
        Assert.Equal(1, harness.Handoffs);
        Assert.Equal(ActivityStatus.Completed, harness.Activity.Status);
    }

    /// <summary>
    /// The customer asked for a person and the tool queued one, so a model with nothing to add does not cost them the
    /// transfer.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("One second.")]
    public async Task ATransferWithNoAnswer_SendsTheBridgeLine_AndHandsTheConversationOver(string remark)
    {
        // Arrange
        var harness = new Harness { ToolCall = Transfer(remark, string.Empty) };

        // Act
        await harness.ReceiveAsync("Can I talk to a person?");

        // Assert
        Assert.Equal([BridgeLine], harness.Sent);
        Assert.Equal(1, harness.Handoffs);
    }

    [Fact]
    public async Task AToolThatDecidedNothing_AndNoAnswer_SendsNothing()
    {
        // Arrange: the tool finds no turn to record on, and tells the model a transfer is not available. The remark before
        // the call is not an answer.
        var harness = new Harness { ToolCall = Transfer("One second.", string.Empty), CanRecordHandoff = false };

        // Act
        await harness.ReceiveAsync("Can I talk to a person?");

        // Assert
        Assert.Equal(1, harness.Completions);
        Assert.Empty(harness.Sent);
        Assert.Equal(0, harness.Handoffs);
        Assert.Equal(ActivityStatus.AwaitingCustomerAnswer, harness.Activity.Status);
    }

    /// <summary>
    /// The judgement whether a reply is due, the reply, and the summary for the person who takes over: only the reply is
    /// asked for with the conversation's session, and all three are what the profile costs.
    /// </summary>
    [Fact]
    public async Task EveryRequestOfATurn_IsTheProfilesUsage()
    {
        // Arrange
        var harness = new Harness { ToolCall = Transfer(null, "I'm connecting you with Ann's team.") };

        // Act
        await harness.ReceiveAsync("Can I talk to a person?");

        // Assert
        Assert.Equal([ProfileId, ProfileId, ProfileId], harness.AskedAs);
    }

    private static ToolCallingCompletion Transfer(string remark, string answer)
        => new()
        {
            ToolName = OmnichannelHandoffHelper.TransferToAgentToolName,
            Remark = remark,
            Answer = answer,
        };

    /// <summary>
    /// One conversation on an automated channel whose subject flow hands over to a queue, answered by the real handler.
    /// </summary>
    private sealed class Harness
    {
        private const string Customer = "ann@example.com";
        private const string SubjectType = "Opportunity";

        private readonly OmnichannelHandoffTurn _handoffTurn = new();
        private readonly List<AIChatSessionPrompt> _prompts = [];
        private readonly AutomatedConversationHandler _handler;

        public Harness()
        {
            _handler = CreateHandler();
        }

        public required ToolCallingCompletion ToolCall { get; init; }

        /// <summary>
        /// Gets a value indicating whether the transfer tool finds the turn it records its decision on.
        /// </summary>
        public bool CanRecordHandoff { get; init; } = true;

        public OmnichannelActivity Activity { get; } = new()
        {
            ItemId = "activity-1",
            Channel = Channel,
            PreferredDestination = Customer,
            SubjectContentType = SubjectType,
            AIProfileId = ProfileId,
            AISessionId = "session-1",
            Status = ActivityStatus.AwaitingCustomerAnswer,
        };

        public List<string> Sent { get; } = [];

        public int Handoffs { get; private set; }

        public int Completions { get; private set; }

        /// <summary>
        /// Gets the profile each request to the model was counted as, in order.
        /// </summary>
        public List<string> AskedAs { get; } = [];

        public Task ReceiveAsync(string content)
            => _handler.HandleAsync(
                new OmnichannelEvent
                {
                    EventType = ReceivedEventType,
                    Message = new OmnichannelMessage
                    {
                        Channel = Channel,
                        CustomerAddress = Customer,
                        ServiceAddress = EndpointAddress,
                        Content = content,
                        ProviderMessageId = "message-1",
                        IsInbound = true,
                    },
                },
                TestContext.Current.CancellationToken);

        private AutomatedConversationHandler CreateHandler()
        {
            var messagingChannel = new Mock<IMessagingChannel>();
            messagingChannel
                .Setup(channel => channel.SendAsync(It.IsAny<MessagingOutboundMessage>(), It.IsAny<CancellationToken>()))
                .Callback<MessagingOutboundMessage, CancellationToken>((message, _) => Sent.Add(message.Body))
                .ReturnsAsync(MessageDispatchResult.Success());

            var channelResolver = new Mock<IMessagingChannelResolver>();
            channelResolver.Setup(resolver => resolver.Get(Channel)).Returns(messagingChannel.Object);

            var sessionManager = new Mock<IAIChatSessionManager>();
            sessionManager
                .Setup(manager => manager.FindByIdAsync("session-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AIChatSession { SessionId = "session-1", ProfileId = ProfileId });

            var promptStore = new Mock<IAIChatSessionPromptStore>();
            promptStore
                .Setup(store => store.GetPromptsAsync("session-1"))
                .ReturnsAsync(() => [.. _prompts]);
            promptStore
                .Setup(store => store.CreateAsync(It.IsAny<AIChatSessionPrompt>(), It.IsAny<CancellationToken>()))
                .Callback<AIChatSessionPrompt, CancellationToken>((prompt, _) => _prompts.Add(prompt));

            var completionService = new Mock<IAICompletionService>();
            completionService
                .Setup(service => service.CompleteAsync(
                    It.IsAny<AIDeployment>(),
                    It.IsAny<IEnumerable<ChatMessage>>(),
                    It.IsAny<AICompletionContext>(),
                    It.IsAny<CancellationToken>()))
                .Returns((AIDeployment _, IEnumerable<ChatMessage> messages, AICompletionContext context, CancellationToken token) =>
                {
                    Completions++;
                    AskedAs.Add(AIAgentUsageScope.Current?.ProfileId);

                    return ToolCall.CompleteAsync(context, messages, CreateToolServices(), token);
                });

            // The judgement whether a reply is due says yes; a handoff's summary reads the same text, which no test looks at.
            var jsonOptions = new DocumentJsonSerializerOptions();
            var judgement = JsonSerializer.Serialize(new { ShouldRespond = true, Reason = "asked" }, jsonOptions.SerializerOptions);
            var client = new Mock<IChatClient>();
            client
                .Setup(value => value.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
                .Callback(() => AskedAs.Add(AIAgentUsageScope.Current?.ProfileId))
                .ReturnsAsync(() => new ChatResponse(new ChatMessage(ChatRole.Assistant, judgement)));

            var clientFactory = new Mock<IAIClientFactory>();
            clientFactory
                .Setup(factory => factory.CreateChatClientAsync(It.IsAny<AIDeployment>(), It.IsAny<Action<ChatClientBuilder>>()))
                .ReturnsAsync(client.Object);

            var deploymentManager = new Mock<IAIDeploymentManager>();
            deploymentManager
                .Setup(manager => manager.ResolveSlotAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<IReadOnlyDictionary<string, string>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AIDeployment { ItemId = "deployment-1" });

            var contextBuilder = new Mock<IAICompletionContextBuilder>();
            contextBuilder
                .Setup(builder => builder.BuildAsync(It.IsAny<AIProfile>(), It.IsAny<Action<AICompletionContext>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((object _, Action<AICompletionContext> configure, CancellationToken _) =>
                {
                    var context = new AICompletionContext();
                    configure?.Invoke(context);

                    return context;
                });

            var profileManager = new Mock<IAIProfileManager>();
            profileManager
                .Setup(manager => manager.FindByIdAsync(ProfileId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AIProfile { ItemId = ProfileId, Type = AIProfileType.Chat });

            var endpointManager = new Mock<IOmnichannelChannelEndpointManager>();
            endpointManager
                .Setup(manager => manager.GetByServiceAddressAsync(Channel, EndpointAddress, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OmnichannelChannelEndpoint { ItemId = EndpointId, Channel = Channel, Value = EndpointAddress });

            var flowSettings = new Mock<ISubjectFlowSettingsService>();
            flowSettings
                .Setup(service => service.FindConfiguredFlowSettingsAsync(SubjectType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SubjectFlowSettings { EnableAgentHandoff = true, HandoffQueueId = "queue-1", HandoffOnUserRequest = true });

            var activityStore = new Mock<IOmnichannelActivityStore>();
            activityStore
                .Setup(store => store.GetAsync(Channel, It.IsAny<IReadOnlyCollection<string>>(), Customer, ActivityInteractionType.Automated, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Activity);
            activityStore
                .Setup(store => store.FindByIdAsync(Activity.ItemId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Activity);

            var handoffService = new Mock<IOmnichannelHandoffService>();
            handoffService.Setup(service => service.CanHandle(Channel)).Returns(true);
            handoffService
                .Setup(service => service.RequestHandoffAsync(It.IsAny<OmnichannelHandoffRequest>(), It.IsAny<CancellationToken>()))
                .Callback(() => Handoffs++)
                .ReturnsAsync(OmnichannelHandoffResult.Success());

            var localLock = new Mock<ILocalLock>();
            localLock
                .Setup(locks => locks.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
                .ReturnsAsync((Mock.Of<ILocker>(), true));

            return new AutomatedConversationHandler(
                [CreateChannel()],
                channelResolver.Object,
                sessionManager.Object,
                promptStore.Object,
                completionService.Object,
                _handoffTurn,
                new InMemoryAutomatedConversationGate(),
                clientFactory.Object,
                deploymentManager.Object,
                contextBuilder.Object,
                profileManager.Object,
                Mock.Of<ITemplateService>(),
                endpointManager.Object,
                flowSettings.Object,
                Mock.Of<IContentManager>(),
                activityStore.Object,
                [handoffService.Object],
                [],
                localLock.Object,
                Mock.Of<ISession>(),
                new StubClock(Now),
                Options.Create(jsonOptions),
                Mock.Of<IToolRegistry>(),
                ChannelToolTestServices.CreateGate(),
                ChannelToolTestServices.CreateToolDefinitions(),
                Mock.Of<IOmnichannelConversationContextFactory>(),
                Mock.Of<IUserAccessor>(),
                NullLogger<AutomatedConversationHandler>.Instance,
                new PassThroughStringLocalizer<AutomatedConversationHandler>());
        }

        private ServiceProvider CreateToolServices()
        {
            var services = new ServiceCollection()
                .AddKeyedSingleton<AITool>(OmnichannelHandoffHelper.TransferToAgentToolName, new TransferToAgentTool());

            if (CanRecordHandoff)
            {
                services.AddSingleton<IOmnichannelHandoffTurn>(_handoffTurn);
            }

            return services.BuildServiceProvider();
        }
    }
}
