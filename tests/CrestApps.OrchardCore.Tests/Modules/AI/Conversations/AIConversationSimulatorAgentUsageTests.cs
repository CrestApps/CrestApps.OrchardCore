using CrestApps.Core.AI;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

/// <summary>
/// A simulated conversation costs the profile under test its answers, and nobody the customer a model plays.
/// </summary>
public sealed class AIConversationSimulatorAgentUsageTests
{
    [Fact]
    public async Task TheAnswersAreTheProfilesUsage_AndTheSimulatedCustomerIsNot()
    {
        // Arrange
        var askedAs = new List<string>();

        var contextBuilder = new Mock<IAICompletionContextBuilder>();
        contextBuilder
            .Setup(builder => builder.BuildAsync(It.IsAny<object>(), It.IsAny<Action<AICompletionContext>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AICompletionContext());

        var completionService = new Mock<IAICompletionService>();
        completionService
            .Setup(service => service.CompleteAsync(It.IsAny<AIDeployment>(), It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
            .Callback(() => askedAs.Add("answer: " + AIAgentUsageScope.Current?.ProfileId))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "We open at 9.")));

        var customer = new Mock<IChatClient>();
        customer
            .Setup(client => client.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
            .Callback(() => askedAs.Add("customer: " + AIAgentUsageScope.Current?.ProfileId))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "When do you open?")));

        var clientFactory = new Mock<IAIClientFactory>();
        clientFactory
            .Setup(factory => factory.CreateChatClientAsync(It.IsAny<AIDeployment>(), It.IsAny<Action<ChatClientBuilder>>()))
            .ReturnsAsync(customer.Object);

        var deploymentManager = new Mock<IAIDeploymentManager>();
        deploymentManager
            .Setup(manager => manager.ResolveSlotAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIDeployment { Name = "chat-main" });

        var toolRegistry = new Mock<IToolRegistry>();
        toolRegistry
            .Setup(registry => registry.GetAllAsync(It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var simulator = new AIConversationSimulator(
            contextBuilder.Object,
            completionService.Object,
            deploymentManager.Object,
            clientFactory.Object,
            toolRegistry.Object,
            Mock.Of<IClock>(),
            new ServiceCollection().BuildServiceProvider());

        // Act
        await simulator.SimulateAsync(
            new AIConversationSimulationRequest { Profile = new AIProfile { ItemId = "profile-1", Name = "support" }, MaxTurns = 2 },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["customer: ", "answer: profile-1", "customer: ", "answer: profile-1"], askedAs);
    }
}
