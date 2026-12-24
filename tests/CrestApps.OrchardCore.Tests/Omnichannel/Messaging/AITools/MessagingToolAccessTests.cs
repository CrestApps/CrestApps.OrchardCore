using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.AI;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.AITools;

/// <summary>
/// Who may call the messaging tools that work on one conversation or list them: each does what the workspace lets the caller
/// do to that conversation, and a list holds only conversations the caller may open.
/// </summary>
public sealed class MessagingToolAccessTests
{
    private readonly MessagingToolHarness _harness = new();

    /// <summary>
    /// The tool, its action argument, and what the workspace must allow on the conversation.
    /// </summary>
    public static TheoryData<string, string, ConversationOperation[]> ConversationTools => new()
    {
        { GetMessagingConversationTool.TheName, null, [ConversationOperation.View] },
        { SendMessagingMessageTool.TheName, null, [ConversationOperation.View, ConversationOperation.Send] },
        { TransferMessagingConversationTool.TheName, null, [ConversationOperation.View, ConversationOperation.Transfer] },
        { UpdateMessagingConversationTool.TheName, "claim", [ConversationOperation.View, ConversationOperation.Claim] },
        { UpdateMessagingConversationTool.TheName, "snooze", [ConversationOperation.View, ConversationOperation.Snooze] },
        { UpdateMessagingConversationTool.TheName, "close", [ConversationOperation.View, ConversationOperation.Close] },
        { UpdateMessagingConversationTool.TheName, "open", [ConversationOperation.View] },
        { UpdateMessagingConversationTool.TheName, "markRead", [ConversationOperation.View] },
        { UpdateMessagingConversationTool.TheName, "favorite", [ConversationOperation.View] },
    };

    [Theory]
    [MemberData(nameof(ConversationTools))]
    public async Task AConversation_IsOpenToTheTool_WhenTheWorkspaceAllowsTheOperation(string toolName, string action, ConversationOperation[] operations)
    {
        // Arrange
        var conversation = _harness.AddConversation();
        var services = _harness.Build();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments(action));

        // Assert
        var asked = services.GetRequiredService<FakeAuthorizationService>().Checks
            .Select(check => check.Resource)
            .OfType<ConversationAuthorizationResource>()
            .ToList();

        Assert.True(decision.IsAllowed);
        Assert.Equal(operations, asked.Select(resource => resource.Operation));
        Assert.All(asked, resource => Assert.Same(conversation, resource.Conversation));
    }

    [Theory]
    [MemberData(nameof(ConversationTools))]
    public async Task AConversation_IsRefused_WithoutOneOfTheOperations_LikeOneThatDoesNotExist(string toolName, string action, ConversationOperation[] operations)
    {
        // Arrange
        _harness.AddConversation();
        var missing = await DecideAsync(toolName, Arguments(action, "gone"));

        foreach (var operation in operations)
        {
            // Act
            var decision = await DecideAsync(toolName, Arguments(action), MessagingToolHarness.Deny(operation));

            // Assert
            Assert.False(decision.IsAllowed);
            Assert.Equal(missing.Reason, decision.Reason);
        }

        Assert.False(missing.IsAllowed);
        Assert.False((await DecideAsync(toolName, Arguments(action), (permission, _) => permission.Name != "UseMessagingWorkspace")).IsAllowed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("archive")]
    public async Task AnUnknownAction_IsRefused(string action)
    {
        // Arrange
        _harness.AddConversation();

        // Act & Assert
        Assert.False((await DecideAsync(UpdateMessagingConversationTool.TheName, Arguments(action))).IsAllowed);
    }

    [Fact]
    public async Task AMessageToARecipient_IsHeldToTheConversationTheyHave()
    {
        // Arrange
        _harness.Endpoints.Add(new OmnichannelChannelEndpoint { ItemId = "endpoint-1", Value = "+15550109000", Capabilities = ["SMS"] });
        _harness.AddConversation();
        var deny = MessagingToolHarness.Deny(ConversationOperation.Send);

        // Act
        var known = await DecideAsync(SendMessagingMessageTool.TheName, new() { ["to"] = "+15550107788", ["body"] = "Hello" }, deny);
        var knownFrom = await DecideAsync(SendMessagingMessageTool.TheName, new() { ["to"] = "+15550107788", ["fromAddressId"] = "endpoint-1", ["body"] = "Hello" }, deny);
        var allowed = await DecideAsync(SendMessagingMessageTool.TheName, new() { ["to"] = "+15550107788", ["body"] = "Hello" });
        var newRecipient = await DecideAsync(SendMessagingMessageTool.TheName, new() { ["to"] = "+15550100001", ["body"] = "Hello" }, deny);
        var withoutWorkspace = await DecideAsync(SendMessagingMessageTool.TheName, new() { ["to"] = "+15550100001", ["body"] = "Hello" }, (permission, _) => permission.Name != "UseMessagingWorkspace");

        // Assert
        Assert.False(known.IsAllowed);
        Assert.False(knownFrom.IsAllowed);
        Assert.True(allowed.IsAllowed);
        Assert.True(newRecipient.IsAllowed);
        Assert.False(withoutWorkspace.IsAllowed);
    }

    [Theory]
    [InlineData(true, "SomethingElse", true)]
    [InlineData(false, "SomethingElse", true)]
    [InlineData(false, "SendMessagesDuringQuietHours", false)]
    public async Task SendingOutsideBusinessHours_NeedsItsOwnPermission(bool isOpen, string missing, bool expected)
    {
        // Arrange
        _harness.AddConversation(configure: conversation =>
        {
            conversation.OwnerType = ConversationOwnerType.Queue;
            conversation.OwnerId = "billing";
        });
        _harness.QueuePolicies.Setup(reader => reader.ReadAsync("billing", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MessagingQueuePolicy(true, 0, "office-hours"));
        _harness.BusinessHours.Setup(gate => gate.IsOpenAsync("office-hours", It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(isOpen);

        // Act
        var decision = await DecideAsync(SendMessagingMessageTool.TheName, Arguments(null), (permission, _) => permission.Name != missing);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("mine", null, true)]
    [InlineData("unassigned", "queue-1", true)]
    [InlineData("unassigned", "queue-2", false)]
    [InlineData("unassigned", null, false)]
    [InlineData("all", "queue-1", false)]
    [InlineData(null, null, false)]
    public async Task AnAgent_ListsTheirOwnConversations_AndTheUnassignedOnesOfTheirQueues(string scope, string queueId, bool expected)
    {
        // Arrange
        _harness.Agent.AllowedQueueIds = ["queue-1"];
        var arguments = new Dictionary<string, object> { ["scope"] = scope, ["queueId"] = queueId };

        // Act
        var agent = await DecideAsync(ListMessagingConversationsTool.TheName, arguments, (permission, _) => permission.Name != "ViewAllMessagingConversations");
        var supervisor = await DecideAsync(ListMessagingConversationsTool.TheName, arguments);

        // Assert
        Assert.Equal(expected, agent.IsAllowed);
        Assert.True(supervisor.IsAllowed);
    }

    [Fact]
    public async Task ListingConversations_NeedsTheWorkspace_AndAnAgentProfileOrTheRightToEveryConversation()
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["scope"] = "mine" };
        var withoutWorkspace = await DecideAsync(ListMessagingConversationsTool.TheName, arguments, (permission, _) => permission.Name != "UseMessagingWorkspace");
        _harness.Agent = null;

        // Act
        var withoutProfile = await DecideAsync(ListMessagingConversationsTool.TheName, arguments, (permission, _) => permission.Name != "ViewAllMessagingConversations");

        // Assert
        Assert.False(withoutWorkspace.IsAllowed);
        Assert.False(withoutProfile.IsAllowed);
    }

    [Fact]
    public async Task AVisitor_IsRefused()
    {
        // Arrange
        _harness.AddConversation();

        // Act & Assert
        Assert.False((await AIToolAccessTestServices.DecideAsync(GetMessagingConversationTool.TheName, _harness.Build(signedIn: false), Arguments(null))).IsAllowed);
    }

    private static Dictionary<string, object> Arguments(string action, string conversationId = "conversation-1")
        => new() { ["conversationId"] = conversationId, ["action"] = action, ["body"] = "Hello" };

    private Task<AIToolAccessDecision> DecideAsync(string toolName, Dictionary<string, object> arguments, Func<Permission, object, bool> authorize = null)
        => AIToolAccessTestServices.DecideAsync(toolName, _harness.Build(authorize: authorize), arguments);
}
