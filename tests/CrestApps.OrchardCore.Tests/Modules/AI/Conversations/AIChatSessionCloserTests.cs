using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Models;
using CrestApps.Core.AI.Chat.Services;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

public sealed class AIChatSessionCloserTests
{
    [Fact]
    public void ASessionTheCustomerSpokeIn_IsClosed_AndOneTheyNeverDid_IsAbandoned()
    {
        Assert.Equal(ChatSessionStatus.Closed, AIChatSessionCloser.GetClosedStatus(
        [
            new AIChatSessionPrompt { Role = ChatRole.Assistant, Content = "Hi, this is Sarah." },
            new AIChatSessionPrompt { Role = ChatRole.User, Content = "Hello?" },
        ]));

        Assert.Equal(ChatSessionStatus.Abandoned, AIChatSessionCloser.GetClosedStatus(
        [
            new AIChatSessionPrompt { Role = ChatRole.Assistant, Content = "Hi, this is Sarah." },
        ]));

        Assert.Equal(ChatSessionStatus.Abandoned, AIChatSessionCloser.GetClosedStatus(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("missing")]
    [InlineData("closed")]
    [InlineData("orphan")]
    public async Task OnlyAnActiveSessionWithItsProfile_IsClosed(string sessionId)
    {
        var sessionStore = new Mock<IAIChatSessionStore>();
        sessionStore
            .Setup(store => store.FindByIdAsync("closed", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIChatSession { SessionId = "closed", ProfileId = "p1", Status = ChatSessionStatus.Closed });
        sessionStore
            .Setup(store => store.FindByIdAsync("orphan", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIChatSession { SessionId = "orphan", ProfileId = "deleted", Status = ChatSessionStatus.Active });

        var promptStore = new Mock<IAIChatSessionPromptStore>();

        // The post-session analysis is never reached: a session that cannot be closed is left before it.
        var closer = new AIChatSessionCloser(
            sessionStore.Object,
            promptStore.Object,
            Mock.Of<IAIProfileManager>(),
            postCloseProcessor: null,
            new ServiceCollection().BuildServiceProvider(),
            Mock.Of<IClock>(),
            NullLogger<AIChatSessionCloser>.Instance);

        Assert.False(await closer.CloseAsync(sessionId, TestContext.Current.CancellationToken));

        sessionStore.Verify(store => store.SaveAsync(It.IsAny<AIChatSession>(), It.IsAny<CancellationToken>()), Times.Never);
        promptStore.Verify(store => store.GetPromptsAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task TheContactMemoryOfAClosedSession_IsTheUsageOfItsProfile()
    {
        // Arrange: the memory service is asked for in the flow its requests would run in. It cannot be created, which the
        // closer logs.
        string rememberedAs = null;
        var services = new ServiceCollection()
            .AddLogging()
            .AddScoped<AIContactMemoryService>(_ =>
            {
                rememberedAs = AIAgentUsageScope.Current?.ProfileId;

                throw new InvalidOperationException("The test stops here.");
            })
            .BuildServiceProvider();

        var processor = new AIChatSessionPostCloseProcessor(
            postSessionProcessingService: null,
            analyticsRecorders: [],
            conversionGoalRecorders: [],
            TimeProvider.System,
            Mock.Of<IOptionsMonitor<AIChatSessionProcessingOptions>>(),
            NullLogger<AIChatSessionPostCloseProcessor>.Instance);

        var closer = new AIChatSessionCloser(
            Mock.Of<IAIChatSessionStore>(),
            Mock.Of<IAIChatSessionPromptStore>(),
            Mock.Of<IAIProfileManager>(),
            processor,
            services,
            Mock.Of<IClock>(),
            NullLogger<AIChatSessionCloser>.Instance);

        // Act
        await closer.CloseAsync(
            new AIProfile { ItemId = "profile-1" },
            new AIChatSession { SessionId = "session-1", ProfileId = "profile-1" },
            [],
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("profile-1", rememberedAs);
        Assert.Null(AIAgentUsageScope.Current);
    }
}
