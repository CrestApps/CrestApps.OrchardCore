using System.Runtime.CompilerServices;
using System.Threading.Channels;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Models;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Hubs;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// <see cref="AIChatHub"/> replaces the framework's <c>ProcessGeneratedPromptAsync</c> to render Liquid templates, so it
/// has to release the YesSql connection before the model runs, as the framework does. A turn waits on the model for
/// seconds, or for minutes when the provider throttles, and a connection held for that time drains the pool.
/// </summary>
public sealed class AIChatHubGeneratedPromptStoreReleaseTests
{
    [Fact]
    public async Task ProcessGeneratedPromptAsync_CommitsTheSessionBeforeTheModelRuns()
    {
        var events = new List<string>();
        var chatSession = new AIChatSession { SessionId = "session-1", ProfileId = "parent-profile" };

        var sessionManager = new Mock<IAIChatSessionManager>();
        sessionManager
            .Setup(manager => manager.SaveAsync(It.IsAny<AIChatSession>(), It.IsAny<CancellationToken>()))
            .Callback(() => events.Add("save-session"))
            .Returns(Task.CompletedTask);

        var promptStore = new Mock<IAIChatSessionPromptStore>();
        promptStore
            .Setup(store => store.CreateAsync(It.IsAny<AIChatSessionPrompt>(), It.IsAny<CancellationToken>()))
            .Callback<AIChatSessionPrompt, CancellationToken>((prompt, _) => events.Add($"create-prompt:{prompt.Content}"))
            .Returns(ValueTask.CompletedTask);

        var committer = new Mock<IStoreCommitter>();
        committer
            .Setup(c => c.CommitAsync(It.IsAny<CancellationToken>()))
            .Callback(() => events.Add("commit"))
            .Returns(ValueTask.CompletedTask);

        var completionContextBuilder = new Mock<IAICompletionContextBuilder>();
        completionContextBuilder
            .Setup(builder => builder.BuildAsync(It.IsAny<object>(), It.IsAny<Action<AICompletionContext>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AICompletionContext());

        var deploymentManager = new Mock<IAIDeploymentManager>();
        deploymentManager
            .Setup(manager => manager.ResolveSlotAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIDeployment { Name = "chat" });

        var completionService = new Mock<IAICompletionService>();
        completionService
            .Setup(service => service.CompleteStreamingAsync(It.IsAny<AIDeployment>(), It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
            .Returns<AIDeployment, IEnumerable<ChatMessage>, AICompletionContext, CancellationToken>((_, _, _, cancellationToken) => StreamAsync(events, cancellationToken));

        var services = new ServiceCollection()
            .AddSingleton(sessionManager.Object)
            .AddSingleton(promptStore.Object)
            .AddSingleton(committer.Object)
            .AddSingleton(LiquidDoubles.Manager())
            .AddSingleton(completionContextBuilder.Object)
            .AddSingleton(deploymentManager.Object)
            .AddSingleton(completionService.Object)
            .AddSingleton(Mock.Of<IAIProfileTextRenderer>(renderer => renderer.RenderAsync(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, object>>()) == Task.FromResult("Summarize the chat.")))
            .BuildServiceProvider();

        var context = new Mock<HubCallerContext>();
        context.SetupGet(c => c.ConnectionId).Returns("connection");
        context.SetupGet(c => c.ConnectionAborted).Returns(CancellationToken.None);

        var hub = new TestAIChatHub(chatSession)
        {
            Clients = new Mock<IHubCallerClients<IAIChatHubClient>>().Object,
            Context = context.Object,
        };
        var channel = Channel.CreateUnbounded<CompletionPartialMessage>();

        await hub.ProcessGeneratedPromptForTestAsync(channel.Writer, services, TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                "save-session",
                "commit",
                "model",
                "create-prompt:Hello",
                "save-session",
                "commit",
            ],
            events);
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(List<string> events, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        events.Add("model");

        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();

        yield return new ChatResponseUpdate(ChatRole.Assistant, "Hello");
    }

    private sealed class TestAIChatHub : AIChatHub
    {
        private readonly AIChatSession _chatSession;

        public TestAIChatHub(AIChatSession chatSession)
            : base(new ServiceCollection().BuildServiceProvider(), TimeProvider.System, NullLogger<AIChatHub>.Instance, new NullStringLocalizer())
        {
            _chatSession = chatSession;
        }

        public Task ProcessGeneratedPromptForTestAsync(ChannelWriter<CompletionPartialMessage> writer, IServiceProvider services, CancellationToken cancellationToken)
            => ProcessGeneratedPromptAsync(
                writer,
                services,
                new AIProfile { ItemId = "template-profile", Name = "Template", PromptTemplate = "Summarize the chat." },
                _chatSession.SessionId,
                new AIProfile { ItemId = "parent-profile" },
                cancellationToken);

        protected override Task<(AIChatSession ChatSession, bool IsNewSession)> GetOrCreateSessionAsync(
            IServiceProvider services,
            string sessionId,
            AIProfile profile,
            string userPrompt)
            => Task.FromResult((_chatSession, false));
    }

    private sealed class NullStringLocalizer : IStringLocalizer<AIChatHub>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
