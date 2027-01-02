using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Guardrails;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Tools;
using CrestApps.OrchardCore.Omnichannel.Sms.Handlers;
using CrestApps.OrchardCore.Omnichannel.Sms.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using ISession = YesSql.ISession;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Infrastructure;
using OrchardCore.Json;
using OrchardCore.Locking;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Sms;

/// <summary>
/// Runs the handler that answers a customer's text with AI, up to the point where the model calls the profile's tools.
/// </summary>
public sealed class SmsOmnichannelEventHandlerTests
{
    /// <summary>
    /// A reply a staff member's request starts must not give the customer what that staff member may do, and one a
    /// background task starts must not run as nobody.
    /// </summary>
    [Fact]
    public async Task TheReplysTools_RunForTheVisitorWhoTexts_WhoeverStartedTheReply()
    {
        // Arrange
        var startedByStaff = new ReplyHarness(new ClaimsPrincipal(new ClaimsIdentity("test")));
        var startedByABackgroundTask = new ReplyHarness(requestUser: null);

        // A tool a caller who is not signed in may not call, such as one that needs a staff permission, is not offered
        // to a texter at all.
        var withAToolVisitorsMayNotCall = new ReplyHarness(requestUser: null, visitorMayCallTheTool: false);

        // Act
        // The handler waits ten seconds before it answers, as a person would, so the replies are made side by side.
        await Task.WhenAll(
            startedByStaff.AnswerTextAsync(TestContext.Current.CancellationToken),
            startedByABackgroundTask.AnswerTextAsync(TestContext.Current.CancellationToken),
            withAToolVisitorsMayNotCall.AnswerTextAsync(TestContext.Current.CancellationToken));

        // Assert
        AssertTheToolRanForAVisitor(startedByStaff, "a staff member's request");
        AssertTheToolRanForAVisitor(startedByABackgroundTask, "a background task");
        Assert.Empty(withAToolVisitorsMayNotCall.Callers);

        // The judgement whether a reply is due is asked for without the conversation's session, and is still what the
        // profile costs.
        Assert.Equal([ReplyHarness.ProfileId], startedByStaff.ClientsCreatedAs);
    }

    /// <summary>
    /// With most providers a response whose model called a tool holds every round: the call, often with no text or with a
    /// remark such as "Let me check that", the tool's result, and the answer last. The customer is texted the answer.
    /// </summary>
    [Fact]
    public async Task TheReplyToAModelThatCallsATool_IsTheAnswerThatFollowsIt()
    {
        // Arrange
        const string bridgeLine = "Thanks! I'm connecting you with a specialist who will continue from here.";
        var transfer = OmnichannelHandoffHelper.TransferToAgentToolName;

        (string Case, ReplyHarness Harness, string[] Sent, int Handoffs)[] replies =
        [
            ("a lookup with no remark", Reply(LookupTool.ToolName, null, "It is $42."), ["It is $42."], 0),
            ("a lookup with a remark", Reply(LookupTool.ToolName, "Let me check that.", "It is $42."), ["It is $42."], 0),

            // The remark before the call is not an answer, so the turn ends as any empty reply does: nothing is sent.
            ("a lookup and no answer", Reply(LookupTool.ToolName, "Let me check that.", string.Empty), [], 0),

            ("a transfer", Reply(transfer, "One second.", "I'm connecting you with Ann's team."), ["I'm connecting you with Ann's team."], 1),

            // The customer asked for a person and the tool queued one, so a model with nothing to add does not cost them
            // the transfer.
            ("a transfer and no answer", Reply(transfer, "One second.", string.Empty), [bridgeLine], 1),
        ];

        // Act
        // The handler waits ten seconds before it answers, as a person would, so the replies are made side by side.
        await Task.WhenAll(replies.Select(reply => reply.Harness.AnswerTextAsync(TestContext.Current.CancellationToken)));

        // Assert
        foreach (var (name, harness, sent, handoffs) in replies)
        {
            Assert.True(harness.Completions == 1, $"The model was asked {harness.Completions} times for {name}.");
            Assert.True(sent.SequenceEqual(harness.Sent), $"The customer was sent [{string.Join(" | ", harness.Sent)}] for {name}.");
            Assert.True(handoffs == harness.Handoffs, $"The conversation was handed over {harness.Handoffs} times for {name}.");
        }
    }

    /// <summary>
    /// A reply that was never sent stays owed, and the recovery task asks the model for it again. The transcript does not
    /// show the tool that ran, so the model calls it again: it gets the first run's result, and nothing is booked twice.
    /// </summary>
    [Fact]
    public async Task ARetriedReply_AnswersWithoutRunningTheToolAgain()
    {
        // Arrange
        var silent = new ToolCallingCompletion { ToolName = LookupTool.ToolName, Remark = "Let me check that." };
        var failing = new ToolCallingCompletion { ToolName = LookupTool.ToolName, FailsAfterTheTool = true };
        var answering = new ToolCallingCompletion { ToolName = LookupTool.ToolName, Answer = "It is $42." };

        (string Case, ReplyHarness Harness, bool SendFails)[] replies =
        [
            ("the model said nothing", new ReplyHarness(requestUser: null) { ToolCall = silent }, false),
            ("the provider failed after the tool ran", new ReplyHarness(requestUser: null) { ToolCall = failing }, false),
            ("the text was refused", new ReplyHarness(requestUser: null) { ToolCall = answering }, true),
        ];

        // Act
        await Task.WhenAll(replies.Select(async reply =>
        {
            reply.Harness.SendFails = reply.SendFails;
            await reply.Harness.AnswerTextAsync(TestContext.Current.CancellationToken);

            Assert.Empty(reply.Harness.Sent);

            reply.Harness.SendFails = false;
            reply.Harness.ToolCall = new ToolCallingCompletion { ToolName = LookupTool.ToolName, Answer = "It is $42." };
            await reply.Harness.AnswerTextAsync(TestContext.Current.CancellationToken);
        }));

        // Assert
        foreach (var (name, harness, _) in replies)
        {
            Assert.True(harness.Completions == 2, $"The model was asked {harness.Completions} times when {name}.");
            Assert.True(harness.Lookup.Runs == 1, $"The tool ran {harness.Lookup.Runs} times when {name}.");
            Assert.False(harness.SentBeforeCommit, $"A restart before the text was sent would have lost what the tool did when {name}.");
            Assert.True(harness.Sent is ["It is $42."], $"The customer was sent [{string.Join(" | ", harness.Sent)}] when {name}.");

            // The model still learns what the tool returned, so it can answer from it.
            Assert.Contains("$42", Assert.Single(harness.ToolCall.ToolResults), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Only a tool that already ran for the message is answered from its record: a tool the first attempt never reached
    /// runs on the retry, and the customer's next message may run any of them again.
    /// </summary>
    [Fact]
    public async Task ARetriedReply_RunsTheToolsThatHaveNotRunForTheMessage()
    {
        // Arrange
        var harness = new ReplyHarness(requestUser: null)
        {
            ToolCall = new ToolCallingCompletion { ToolName = LookupTool.ToolName, FailsAfterTheTool = true },
        };

        // Act
        await harness.AnswerTextAsync(TestContext.Current.CancellationToken);

        harness.ToolCall = new ToolCallingCompletion { FirstToolName = LookupTool.ToolName, ToolName = CallerRecordingTool.ToolName, Answer = "It is $42." };
        await harness.AnswerTextAsync(TestContext.Current.CancellationToken);
        var runsAfterRetry = (Lookup: harness.Lookup.Runs, Other: harness.Callers.Count);

        harness.ToolCall = new ToolCallingCompletion { ToolName = LookupTool.ToolName, Answer = "Still $42." };
        await harness.AnswerTextAsync(TestContext.Current.CancellationToken, "And now?");

        // Assert
        Assert.Equal((1, 1), runsAfterRetry);
        Assert.Equal(2, harness.Lookup.Runs);
        Assert.Equal(["It is $42.", "Still $42."], harness.Sent);
    }

    /// <summary>
    /// A text that arrives while the reply is still owed is answered together with the first one, so the tool that ran for
    /// the first text must not run again for the pair: the customer who writes "hello?" would get a second callback.
    /// </summary>
    [Fact]
    public async Task AReplyOwedForTwoTexts_DoesNotRunAgainTheToolThatRanForTheFirst()
    {
        // Arrange
        var harness = new ReplyHarness(requestUser: null)
        {
            ToolCall = new ToolCallingCompletion { ToolName = LookupTool.ToolName, FailsAfterTheTool = true },
        };

        // Act: the reply to the first text is never sent, and the customer writes again.
        await harness.AnswerTextAsync(TestContext.Current.CancellationToken);

        harness.ToolCall = new ToolCallingCompletion { ToolName = LookupTool.ToolName, Answer = "It is $42." };
        await harness.AnswerTextAsync(TestContext.Current.CancellationToken, "Hello?");

        // Assert
        Assert.Equal(1, harness.Lookup.Runs);
        Assert.Equal(["It is $42."], harness.Sent);
        Assert.Contains("$42", Assert.Single(harness.ToolCall.ToolResults), StringComparison.Ordinal);
    }

    private static ReplyHarness Reply(string toolName, string remark, string answer)
        => new(requestUser: null)
        {
            ToolCall = new ToolCallingCompletion { ToolName = toolName, Remark = remark, Answer = answer },
        };

    private static void AssertTheToolRanForAVisitor(ReplyHarness harness, string startedBy)
    {
        Assert.True(harness.Callers.Count == 1, $"The tool of the reply started by {startedBy} ran {harness.Callers.Count} times.");
        Assert.True(harness.Callers[0] is { Identity.IsAuthenticated: false }, $"The tool of the reply started by {startedBy} ran for {Describe(harness.Callers[0])}, not for a visitor.");
    }

    private static string Describe(ClaimsPrincipal caller)
    {
        return caller is null
            ? "nobody"
            : "a signed-in user";
    }

    /// <summary>
    /// One text from a customer, in a conversation whose AI profile has tools and may be handed to a person. Unless
    /// <see cref="ToolCall"/> says otherwise, the model calls the profile's tools and then says nothing, so the turn ends
    /// there: no text is sent and no work is left for later.
    /// </summary>
    private sealed class ReplyHarness
    {
        private const string Customer = "+17025550142";
        private const string Number = "+17025550100";

        private const string SubjectType = "Opportunity";

        /// <summary>
        /// The AI profile that answers.
        /// </summary>
        public const string ProfileId = "profile-1";

        private readonly HttpContextAccessor _httpContextAccessor = new();
        private readonly OmnichannelHandoffTurn _handoffTurn = new();
        private readonly ClaimsPrincipal _requestUser;
        private readonly SmsOmnichannelEventHandler _handler;

        /// <summary>
        /// Initializes a new instance of the <see cref="ReplyHarness"/> class.
        /// </summary>
        /// <param name="requestUser">The user whose request starts the reply, or <see langword="null"/> when no request does.</param>
        /// <param name="visitorMayCallTheTool">Whether a caller who is not signed in may call the profile's tool.</param>
        public ReplyHarness(ClaimsPrincipal requestUser, bool visitorMayCallTheTool = true)
        {
            _requestUser = requestUser;
            _handler = CreateHandler(new UserAccessor(_httpContextAccessor), visitorMayCallTheTool);
        }

        /// <summary>
        /// Gets the profile each request made without the conversation's session was counted as.
        /// </summary>
        public List<string> ClientsCreatedAs { get; } = [];

        /// <summary>
        /// Gets who the caller was, each time the tool ran.
        /// </summary>
        public List<ClaimsPrincipal> Callers { get; } = [];

        /// <summary>
        /// Gets or sets how the model answers when it calls one tool first, or <see langword="null"/> to call the profile's
        /// tools and say nothing.
        /// </summary>
        public ToolCallingCompletion ToolCall { get; set; }

        /// <summary>
        /// Gets the tool of the profile that looks something up.
        /// </summary>
        public LookupTool Lookup { get; } = new();

        /// <summary>
        /// Gets or sets a value indicating whether the provider refuses the texts it is given.
        /// </summary>
        public bool SendFails { get; set; }

        /// <summary>
        /// Gets the texts the customer was sent.
        /// </summary>
        public List<string> Sent { get; } = [];

        /// <summary>
        /// Gets how often the conversation was handed to a person.
        /// </summary>
        public int Handoffs { get; private set; }

        /// <summary>
        /// Gets how often the model was asked for a reply.
        /// </summary>
        public int Completions { get; private set; }

        /// <summary>
        /// Gets a value indicating whether a text was given to the provider before what the tools did was committed.
        /// </summary>
        public bool SentBeforeCommit { get; private set; }

        /// <summary>
        /// Gives the handler the customer's text, as the request or the background task that received it does. The same
        /// text again, while it is unanswered, is the recovery task asking for the owed reply.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="text">What the customer wrote.</param>
        public async Task AnswerTextAsync(CancellationToken cancellationToken, string text = "Hi")
        {
            // Kept for this asynchronous flow only, so replies made side by side each have their own request.
            _httpContextAccessor.HttpContext = _requestUser is null
                ? null
                : new DefaultHttpContext { User = _requestUser };

            await _handler.HandleAsync(
                new OmnichannelEvent
                {
                    EventType = OmnichannelConstants.Events.SmsReceived,
                    Message = new OmnichannelMessage
                    {
                        Channel = OmnichannelConstants.Channels.Sms,
                        CustomerAddress = Customer,
                        ServiceAddress = Number,
                        Content = text,
                        IsInbound = true,
                    },
                },
                cancellationToken);
        }

        private SmsOmnichannelEventHandler CreateHandler(UserAccessor userAccessor, bool visitorMayCallTheTool)
        {
            // No client is given, so the judgement fails and the handler replies.
            var clientFactory = new Mock<IAIClientFactory>();
            clientFactory
                .Setup(factory => factory.CreateChatClientAsync(It.IsAny<AIDeployment>(), It.IsAny<Action<ChatClientBuilder>>()))
                .Callback(() => ClientsCreatedAs.Add(AIAgentUsageScope.Current?.ProfileId));

            var profile = new AIProfile { ItemId = ProfileId, Type = AIProfileType.Chat };
            var chatSession = new AIChatSession { SessionId = "session-1", ProfileId = profile.ItemId };
            var endpoint = new OmnichannelChannelEndpoint { ItemId = "line-1", Channel = OmnichannelConstants.Channels.Sms, Value = Number };

            var activity = new OmnichannelActivity
            {
                ItemId = "activity-1",
                Channel = OmnichannelConstants.Channels.Sms,
                PreferredDestination = Customer,
                SubjectContentType = SubjectType,
                AIProfileId = profile.ItemId,
                AISessionId = chatSession.SessionId,
                Status = ActivityStatus.AwaitingCustomerAnswer,
            };

            var sessionManager = new Mock<IAIChatSessionManager>();
            sessionManager
                .Setup(manager => manager.FindByIdAsync(chatSession.SessionId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(chatSession);

            // Kept as documents, so only what is written to the store is read back.
            var prompts = new List<(string ItemId, string Document)>();
            var promptStore = new Mock<IAIChatSessionPromptStore>();
            promptStore
                .Setup(store => store.GetPromptsAsync(chatSession.SessionId))
                .ReturnsAsync(() => [.. prompts.Select(prompt => JsonSerializer.Deserialize<AIChatSessionPrompt>(prompt.Document))]);
            promptStore
                .Setup(store => store.CreateAsync(It.IsAny<AIChatSessionPrompt>(), It.IsAny<CancellationToken>()))
                .Callback<AIChatSessionPrompt, CancellationToken>((prompt, _) => prompts.Add((prompt.ItemId, JsonSerializer.Serialize(prompt))));

            var uncommitted = false;
            promptStore
                .Setup(store => store.UpdateAsync(It.IsAny<AIChatSessionPrompt>(), It.IsAny<CancellationToken>()))
                .Callback<AIChatSessionPrompt, CancellationToken>((prompt, _) =>
                {
                    prompts[prompts.FindIndex(stored => stored.ItemId == prompt.ItemId)] = (prompt.ItemId, JsonSerializer.Serialize(prompt));
                    uncommitted = true;
                });

            var session = new Mock<ISession>();
            session
                .Setup(store => store.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Callback(() => uncommitted = false)
                .Returns(Task.CompletedTask);

            var profileManager = new Mock<IAIProfileManager>();
            profileManager
                .Setup(manager => manager.FindByIdAsync(profile.ItemId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(profile);

            var endpointManager = new Mock<IOmnichannelChannelEndpointManager>();
            endpointManager
                .Setup(manager => manager.GetByServiceAddressAsync(OmnichannelConstants.Channels.Sms, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(endpoint);

            var activityStore = new Mock<IOmnichannelActivityStore>();
            activityStore
                .Setup(store => store.GetAsync(OmnichannelConstants.Channels.Sms, It.IsAny<IReadOnlyCollection<string>>(), Customer, ActivityInteractionType.Automated, It.IsAny<CancellationToken>()))
                .ReturnsAsync(activity);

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
                .ReturnsAsync(() => new AICompletionContext());

            var toolRegistry = new Mock<IToolRegistry>();
            toolRegistry
                .Setup(registry => registry.GetAllAsync(It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                [
                    new ToolRegistryEntry
                    {
                        Id = CallerRecordingTool.ToolName,
                        Name = CallerRecordingTool.ToolName,
                        Source = ToolRegistryEntrySource.Local,

                        // Only a visitor is ever asked about: the texter is not signed in.
                        AccessSubject = AIToolAccessSubject.Create(
                            AIToolAccessSubjectType.CodeTool,
                            CallerRecordingTool.ToolName,
                            null,
                            visitorMayCallTheTool ? AIToolAccessRule.AnonymousSafe : AIToolAccessRule.SignedInUser),
                        CreateAsync = _ => ValueTask.FromResult<AITool>(new CallerRecordingTool(Callers)),
                    },
                    Lookup.ToEntry(),
                ]);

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

                    return ToolCall is null
                        ? CallToolsAsync(context, userAccessor, token)
                        : ToolCall.CompleteAsync(context, messages, CreateToolServices(userAccessor), token);
                });

            var flowSettings = new Mock<ISubjectFlowSettingsService>();
            flowSettings
                .Setup(service => service.FindConfiguredFlowSettingsAsync(SubjectType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SubjectFlowSettings { EnableAgentHandoff = true, HandoffQueueId = "queue-1", HandoffOnUserRequest = true });

            var handoffService = new Mock<IOmnichannelHandoffService>();
            handoffService.Setup(service => service.CanHandle(OmnichannelConstants.Channels.Sms)).Returns(true);
            handoffService
                .Setup(service => service.RequestHandoffAsync(It.IsAny<OmnichannelHandoffRequest>(), It.IsAny<CancellationToken>()))
                .Callback(() => Handoffs++)
                .ReturnsAsync(OmnichannelHandoffResult.Success());

            var smsProviderRouter = new Mock<ISmsProviderRouter>();
            smsProviderRouter
                .Setup(router => router.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SmsMessage message, OutboundPermit _, CancellationToken _) =>
                {
                    SentBeforeCommit |= uncommitted;

                    if (SendFails)
                    {
                        return Result.Failed(new ResultError { Message = new LocalizedString("Unreachable", "The number is unreachable.") });
                    }

                    Sent.Add(message.Body);

                    return Result.Success();
                });

            var localLock = new Mock<ILocalLock>();
            localLock
                .Setup(locks => locks.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
                .ReturnsAsync((Mock.Of<ILocker>(), true));

            return new SmsOmnichannelEventHandler(
                sessionManager.Object,
                promptStore.Object,
                completionService.Object,
                _handoffTurn,
                new InMemoryAutomatedConversationGate(),
                // With no model to ask whether a reply is due, the handler answers.
                clientFactory.Object,
                deploymentManager.Object,
                contextBuilder.Object,
                profileManager.Object,
                Mock.Of<ITemplateService>(),
                endpointManager.Object,
                flowSettings.Object,
                Mock.Of<IContentManager>(),
                new StubClock(),
                session.Object,
                TestAutomatedTexts.Over(smsProviderRouter.Object, TestOutbound.NowUtc, new SharedNumberOptOutResolver(), Mock.Of<IContentManager>()),
                activityStore.Object,
                [handoffService.Object],
                localLock.Object,
                [],
                Options.Create(new DocumentJsonSerializerOptions()),
                RedactorProviderFactory.Create(),
                toolRegistry.Object,
                CrestApps.OrchardCore.Tests.Omnichannel.ChannelToolTestServices.CreateGate(),
                CrestApps.OrchardCore.Tests.Omnichannel.ChannelToolTestServices.CreateToolDefinitions(),
                new OmnichannelConversationContextFactory(Mock.Of<IContentManager>(), Mock.Of<ICatalog<OmnichannelCampaign>>(), Mock.Of<IOmnichannelChannelEndpointStore>()),
                Mock.Of<IAIConversationTurnNotifier>(),
                userAccessor,
                new AIGuardrailService(deploymentManager.Object, Mock.Of<IAIClientFactory>(), Mock.Of<ITemplateService>(), [], NullLogger<AIGuardrailService>.Instance),
                NullLogger<SmsOmnichannelEventHandler>.Instance,
                new PassThroughStringLocalizer<SmsOmnichannelEventHandler>());
        }

        /// <summary>
        /// Stands in for the model: calls every tool of the profile, then says nothing.
        /// </summary>
        private static async Task<ChatResponse> CallToolsAsync(AICompletionContext context, IUserAccessor userAccessor, CancellationToken cancellationToken)
        {
            using var services = new ServiceCollection()
                .AddSingleton(userAccessor)
                .BuildServiceProvider();

            var entries = (IEnumerable<ToolRegistryEntry>)context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey];

            foreach (var entry in entries.Where(entry => entry.Source != ToolRegistryEntrySource.System))
            {
                var tool = (AIFunction)await entry.CreateAsync(services);

                await tool.InvokeAsync(new AIFunctionArguments { Services = services }, cancellationToken);
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, string.Empty));
        }

        private ServiceProvider CreateToolServices(IUserAccessor userAccessor)
            => new ServiceCollection()
                .AddSingleton(userAccessor)
                .AddSingleton<IOmnichannelHandoffTurn>(_handoffTurn)
                .AddKeyedSingleton<AITool>(OmnichannelHandoffHelper.TransferToAgentToolName, new TransferToAgentTool())
                .BuildServiceProvider();
    }

    /// <summary>
    /// A tool that writes down who <see cref="IUserAccessor"/> says the caller is while it runs.
    /// </summary>
    private sealed class CallerRecordingTool : AIFunction
    {
        public const string ToolName = "recordCaller";

        private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>("""{ "type": "object", "properties": {} }""");

        private readonly List<ClaimsPrincipal> _callers;

        /// <summary>
        /// Initializes a new instance of the <see cref="CallerRecordingTool"/> class.
        /// </summary>
        /// <param name="callers">Receives the caller of each run.</param>
        public CallerRecordingTool(List<ClaimsPrincipal> callers)
        {
            _callers = callers;
        }

        /// <inheritdoc/>
        public override string Name => ToolName;

        /// <inheritdoc/>
        public override JsonElement JsonSchema => _jsonSchema;

        /// <inheritdoc/>
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            _callers.Add(arguments.Services.GetRequiredService<IUserAccessor>().User);

            return ValueTask.FromResult<object>("Done.");
        }
    }
}
