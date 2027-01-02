using System.Runtime.CompilerServices;
using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Security;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Chat.Hubs;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// What the chat page sends through the hub without a chat session on the request still counts as the usage of the AI
/// profile that ran: the page's own calls are made here, and the agent is read where the model is asked.
/// </summary>
public sealed class AIChatHubAgentUsageTests
{
    [Fact]
    public async Task ATemplatePromptPickedInAChat_IsTheTemplatesUsage_NotTheChats()
    {
        // Arrange
        var harness = new Harness();

        // Act
        await harness.SendAsync("template", prompt: null, sessionProfileId: "chat");

        // Assert
        Assert.Equal(["Follow-up writer"], harness.AskedAs);
        Assert.Null(AIAgentUsageScope.Current);
    }

    [Fact]
    public async Task AUtilityProfileThatIsTested_IsItsOwnUsage_WithTheCheckOfTheMessage()
    {
        // Arrange
        var harness = new Harness();

        // Act
        await harness.SendAsync("utility", prompt: "Which desk?", sessionProfileId: null);

        // Assert
        Assert.Equal(["Ticket triage"], harness.CheckedAs);
        Assert.Equal(["Ticket triage"], harness.AskedAs);
    }

    [Fact]
    public async Task ATitleTheModelWrites_IsTheUsageOfTheChatsProfile()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var title = await harness.Hub.GenerateTitleForTestAsync(harness.Services);

        // Assert
        Assert.Equal("An answer", title);
        Assert.Equal(["Support"], harness.AskedAs);
    }

    [Fact]
    public async Task DictationAndSpokenConversations_RunAsTheProfileOfTheChat()
    {
        // Arrange: the profile is looked up before any speech is sent, in the flow the speech clients run in.
        var harness = new Harness();

        // Act
        await harness.Hub.SendAudioStream("unknown", "session-1", Audio());
        await harness.Hub.StartConversation("unknown", "session-1", Audio());

        // Assert
        Assert.Equal(["unknown", "unknown"], harness.LookedUpAs);
    }

    private static async IAsyncEnumerable<string> Audio()
    {
        await Task.CompletedTask;

        yield break;
    }

    private sealed class Harness
    {
        public Harness()
        {
            var profiles = new Dictionary<string, AIProfile>(StringComparer.Ordinal)
            {
                ["chat"] = ChatProfile(),
                ["utility"] = new() { ItemId = "utility", Name = "triage", DisplayText = "Ticket triage", Type = AIProfileType.Utility },
                ["template"] = new() { ItemId = "template", Name = "follow-up", DisplayText = "Follow-up writer", Type = AIProfileType.TemplatePrompt, PromptTemplate = "Write." },
            };

            var profileManager = new Mock<IAIProfileManager>();
            profileManager
                .Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback(() => LookedUpAs.Add(AIAgentUsageScope.Current?.ProfileId))
                .ReturnsAsync((string id, CancellationToken _) => profiles.GetValueOrDefault(id));

            var contextBuilder = new Mock<IAICompletionContextBuilder>();
            contextBuilder
                .Setup(builder => builder.BuildAsync(It.IsAny<object>(), It.IsAny<Action<AICompletionContext>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new AICompletionContext());

            var deployment = new AIDeployment { Name = "chat-main" };
            var deploymentManager = new Mock<IAIDeploymentManager>();
            deploymentManager
                .Setup(manager => manager.ResolveSlotAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(deployment);

            var completionService = new Mock<IAICompletionService>();
            completionService
                .Setup(service => service.CompleteStreamingAsync(It.IsAny<AIDeployment>(), It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
                .Returns((AIDeployment _, IEnumerable<ChatMessage> _, AICompletionContext _, CancellationToken token) => StreamAsync(token));
            completionService
                .Setup(service => service.CompleteAsync(It.IsAny<AIDeployment>(), It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
                .Callback(RecordAgent)
                .ReturnsAsync(() => new ChatResponse(new ChatMessage(ChatRole.Assistant, "An answer")));

            var security = new Mock<IPromptSecurityService>();
            security
                .Setup(service => service.ValidateInputAsync(It.IsAny<PromptSecurityContext>(), It.IsAny<CancellationToken>()))
                .Callback(() => CheckedAs.Add(AIAgentUsageScope.Current?.Name))
                .ReturnsAsync(PromptSecurityResult.Safe);

            var renderer = new Mock<IAIProfileTextRenderer>();
            renderer
                .Setup(service => service.RenderAsync(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, object>>()))
                .ReturnsAsync("Write a follow-up.");

            Services = new ServiceCollection()
                .AddSingleton(profileManager.Object)
                .AddSingleton(contextBuilder.Object)
                .AddSingleton(deploymentManager.Object)
                .AddSingleton(completionService.Object)
                .AddSingleton(security.Object)
                .AddSingleton(renderer.Object)
                .AddSingleton(Mock.Of<ITemplateService>())
                .AddSingleton(Mock.Of<IAIClientFactory>())
                .AddSingleton(Mock.Of<IAIChatSessionManager>())
                .AddSingleton(Mock.Of<IAIChatSessionPromptStore>())
                .BuildServiceProvider();

            var clients = new Mock<IHubCallerClients<IAIChatHubClient>>();
            clients.SetupGet(value => value.Caller).Returns(Mock.Of<IAIChatHubClient>());

            var context = new Mock<HubCallerContext>();
            context.SetupGet(value => value.ConnectionId).Returns("connection-1");
            context.SetupGet(value => value.ConnectionAborted).Returns(CancellationToken.None);
            context.SetupGet(value => value.Features).Returns(new FeatureCollection());
            context.SetupGet(value => value.Items).Returns(new Dictionary<object, object>());
            context.SetupGet(value => value.User).Returns(new ClaimsPrincipal(new ClaimsIdentity("Test")));

            Hub = new TestAIChatHub(Services)
            {
                Clients = clients.Object,
                Context = context.Object,
            };
        }

        public ServiceProvider Services { get; }

        public TestAIChatHub Hub { get; }

        /// <summary>
        /// Gets the agent each request to the model was counted as.
        /// </summary>
        public List<string> AskedAs { get; } = [];

        /// <summary>
        /// Gets the agent each check of a message was counted as.
        /// </summary>
        public List<string> CheckedAs { get; } = [];

        /// <summary>
        /// Gets the agent that was running each time a profile was looked up.
        /// </summary>
        public List<string> LookedUpAs { get; } = [];

        public async Task SendAsync(string profileId, string prompt, string sessionProfileId)
        {
            var answer = Hub.SendMessage(profileId, prompt, sessionId: null, sessionProfileId, TestContext.Current.CancellationToken);
            var text = new List<string>();

            await foreach (var message in answer.ReadAllAsync(TestContext.Current.CancellationToken))
            {
                text.Add(message.Content);
            }

            Assert.Equal(["An ", "answer"], text);
        }

        private void RecordAgent()
            => AskedAs.Add(AIAgentUsageScope.Current?.Name);

        // The usage of a streamed answer is recorded when its stream ends, so the agent is read after the last chunk.
        private async IAsyncEnumerable<ChatResponseUpdate> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, "An ");

            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();

            yield return new ChatResponseUpdate(ChatRole.Assistant, "answer");

            RecordAgent();
        }
    }

    private static AIProfile ChatProfile()
        => new() { ItemId = "chat", Name = "support", DisplayText = "Support", Type = AIProfileType.Chat, TitleType = AISessionTitleType.Generated };

    // The production hub runs each call in a shell scope, asks the access evaluator, and reads and saves sessions; the test
    // supplies those, so what is exercised is the hub's own path from the page's call to the model.
    private sealed class TestAIChatHub : AIChatHub
    {
        private readonly IServiceProvider _services;

        public TestAIChatHub(IServiceProvider services)
            : base(services, TimeProvider.System, NullLogger<AIChatHub>.Instance, new PassThroughStringLocalizer<AIChatHub>())
        {
            _services = services;
        }

        public Task<string> GenerateTitleForTestAsync(IServiceProvider services)
            => GenerateSessionTitleAsync(services, ChatProfile(), "Hello");

        protected override Task ExecuteInScopeAsync(Func<IServiceProvider, Task> action)
            => action(_services);

        protected override Task<bool> AuthorizeProfileAsync(IServiceProvider services, AIProfile profile)
            => Task.FromResult(true);

        protected override Task<(AIChatSession ChatSession, bool IsNewSession)> GetOrCreateSessionAsync(IServiceProvider services, string sessionId, AIProfile profile, string userPrompt)
            => Task.FromResult((new AIChatSession { SessionId = "session-1", ProfileId = profile.ItemId }, true));

        protected override Task SaveChatSessionAsync(IServiceProvider services, IAIChatSessionManager sessionManager, AIChatSession chatSession)
            => Task.CompletedTask;

        protected override Task CommitChangesAsync(IServiceProvider services)
            => Task.CompletedTask;
    }
}
