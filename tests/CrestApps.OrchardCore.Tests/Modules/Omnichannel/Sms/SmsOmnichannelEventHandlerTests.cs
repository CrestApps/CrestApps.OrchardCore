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
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Sms.Handlers;
using CrestApps.OrchardCore.Omnichannel.Sms.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Json;
using OrchardCore.Locking;
using ISession = YesSql.ISession;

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
    }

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
    /// One text from a customer, in a conversation whose AI profile has one tool. The model calls the tool and then says
    /// nothing, so the turn ends there: no text is sent and no work is left for later.
    /// </summary>
    private sealed class ReplyHarness
    {
        private const string Customer = "+17025550142";
        private const string Number = "+17025550100";

        private readonly HttpContextAccessor _httpContextAccessor = new();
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
        /// Gets who the caller was, each time the tool ran.
        /// </summary>
        public List<ClaimsPrincipal> Callers { get; } = [];

        /// <summary>
        /// Gives the handler the customer's text, as the request or the background task that received it does.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async Task AnswerTextAsync(CancellationToken cancellationToken)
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
                        Content = "Hi",
                        IsInbound = true,
                    },
                },
                cancellationToken);
        }

        private SmsOmnichannelEventHandler CreateHandler(UserAccessor userAccessor, bool visitorMayCallTheTool)
        {
            var profile = new AIProfile { ItemId = "profile-1", Type = AIProfileType.Chat };
            var chatSession = new AIChatSession { SessionId = "session-1", ProfileId = profile.ItemId };
            var endpoint = new OmnichannelChannelEndpoint { ItemId = "line-1", Channel = OmnichannelConstants.Channels.Sms, Value = Number };

            var activity = new OmnichannelActivity
            {
                ItemId = "activity-1",
                Channel = OmnichannelConstants.Channels.Sms,
                PreferredDestination = Customer,
                AIProfileId = profile.ItemId,
                AISessionId = chatSession.SessionId,
                Status = ActivityStatus.AwaitingCustomerAnswer,
            };

            var sessionManager = new Mock<IAIChatSessionManager>();
            sessionManager
                .Setup(manager => manager.FindByIdAsync(chatSession.SessionId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(chatSession);

            var prompts = new List<AIChatSessionPrompt>();
            var promptStore = new Mock<IAIChatSessionPromptStore>();
            promptStore
                .Setup(store => store.GetPromptsAsync(chatSession.SessionId))
                .ReturnsAsync(() => [.. prompts]);
            promptStore
                .Setup(store => store.CreateAsync(It.IsAny<AIChatSessionPrompt>(), It.IsAny<CancellationToken>()))
                .Callback<AIChatSessionPrompt, CancellationToken>((prompt, _) => prompts.Add(prompt));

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
                ]);

            var completionService = new Mock<IAICompletionService>();
            completionService
                .Setup(service => service.CompleteAsync(
                    It.IsAny<AIDeployment>(),
                    It.IsAny<IEnumerable<ChatMessage>>(),
                    It.IsAny<AICompletionContext>(),
                    It.IsAny<CancellationToken>()))
                .Returns((AIDeployment _, IEnumerable<ChatMessage> _, AICompletionContext context, CancellationToken token) => CallToolsAsync(context, userAccessor, token));

            var localLock = new Mock<ILocalLock>();
            localLock
                .Setup(locks => locks.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
                .ReturnsAsync((Mock.Of<ILocker>(), true));

            return new SmsOmnichannelEventHandler(
                sessionManager.Object,
                promptStore.Object,
                completionService.Object,
                new OmnichannelHandoffTurn(),
                new InMemoryAutomatedConversationGate(),
                // With no model to ask whether a reply is due, the handler answers.
                Mock.Of<IAIClientFactory>(),
                deploymentManager.Object,
                contextBuilder.Object,
                profileManager.Object,
                Mock.Of<ITemplateService>(),
                endpointManager.Object,
                Mock.Of<ISubjectFlowSettingsService>(),
                Mock.Of<IContentManager>(),
                new StubClock(),
                Mock.Of<ISession>(),
                Mock.Of<ISmsProviderRouter>(),
                activityStore.Object,
                [],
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
        /// Stands in for the model: calls every tool the reply offers, then says nothing.
        /// </summary>
        private static async Task<ChatResponse> CallToolsAsync(AICompletionContext context, IUserAccessor userAccessor, CancellationToken cancellationToken)
        {
            using var services = new ServiceCollection()
                .AddSingleton(userAccessor)
                .BuildServiceProvider();

            foreach (var entry in (IEnumerable<ToolRegistryEntry>)context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey])
            {
                var tool = (AIFunction)await entry.CreateAsync(services);

                await tool.InvokeAsync(new AIFunctionArguments { Services = services }, cancellationToken);
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, string.Empty));
        }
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
