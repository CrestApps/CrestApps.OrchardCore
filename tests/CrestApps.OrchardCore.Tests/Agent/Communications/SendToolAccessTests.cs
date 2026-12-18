using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Communications;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore;
using OrchardCore.Infrastructure;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.Agent.Communications;

/// <summary>
/// The tools that send a message are not open relays: a caller without their permission sends only to the customer of
/// the conversation, read from the channel, and a visitor sends nothing.
/// </summary>
public sealed class SendToolAccessTests
{
    private const string Customer = "+17025550100";

    [Fact]
    public async Task SendSmsMessage_Visitor_IsRefused()
    {
        // Arrange: a texter on a public profile.
        var services = AgentToolTestContext.CreateServices(signedIn: false, authorize: (_, _) => false).BuildServiceProvider();

        // Act
        var decision = await DecideInConversationAsync(SendSmsTool.TheName, services, AIConversationChannels.Sms, new() { ["phone"] = "+15550001111", ["body"] = "Hi" });

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public async Task SendSmsMessage_WithoutPermission_TextsOnlyTheCustomerOfTheConversation()
    {
        // Arrange
        var services = AgentToolTestContext.CreateServices(authorize: (_, _) => false).BuildServiceProvider();

        // Act
        var stranger = await DecideInConversationAsync(SendSmsTool.TheName, services, AIConversationChannels.Sms, new() { ["phone"] = "+15550001111", ["body"] = "Hi" });
        var customer = await DecideInConversationAsync(SendSmsTool.TheName, services, AIConversationChannels.Sms, new() { ["phone"] = "+1 (702) 555-0100", ["body"] = "Hi" });
        var unnamed = await DecideInConversationAsync(SendSmsTool.TheName, services, AIConversationChannels.Phone, new() { ["body"] = "Hi" });
        var chat = await DecideInConversationAsync(SendSmsTool.TheName, services, AIConversationChannels.Chat, new() { ["phone"] = Customer, ["body"] = "Hi" });
        var outside = await AIToolAccessTestServices.DecideAsync(SendSmsTool.TheName, services, new() { ["phone"] = Customer, ["body"] = "Hi" });

        // Assert
        Assert.False(stranger.IsAllowed);
        Assert.True(customer.IsAllowed);
        Assert.Equal(Customer, Assert.IsType<AIConversationRecipient>(customer.Record).Address);
        Assert.True(unnamed.IsAllowed);
        Assert.False(chat.IsAllowed);
        Assert.False(outside.IsAllowed);
        Assert.Equal(stranger.Reason, outside.Reason);
    }

    [Fact]
    public async Task SendSmsMessage_WithPermission_TextsAnyNumber()
    {
        // Arrange
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => permission.Name == "SendSmsWithAITools").BuildServiceProvider();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SendSmsTool.TheName, services, new() { ["phone"] = "+15550001111", ["body"] = "Hi" });

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Null(decision.Record);
    }

    [Fact]
    public async Task SendEmail_WithoutPermission_WritesOnlyToTheCustomer_AndSendsNoCopies()
    {
        // Arrange
        var services = AgentToolTestContext.CreateServices(authorize: (_, _) => false).BuildServiceProvider();

        // Act
        var stranger = await DecideInConversationAsync(SendEmailTool.TheName, services, AIConversationChannels.Email, new() { ["to"] = "someone@example.com", ["subject"] = "S", ["body"] = "B" }, "ann@example.com");
        var copy = await DecideInConversationAsync(SendEmailTool.TheName, services, AIConversationChannels.Email, new() { ["to"] = "ANN@example.com", ["bcc"] = "someone@example.com", ["subject"] = "S", ["body"] = "B" }, "ann@example.com");
        var customer = await DecideInConversationAsync(SendEmailTool.TheName, services, AIConversationChannels.Email, new() { ["to"] = "ANN@example.com", ["subject"] = "S", ["body"] = "B" }, "ann@example.com");
        var noEmailChannel = await DecideInConversationAsync(SendEmailTool.TheName, services, AIConversationChannels.Sms, new() { ["to"] = "ann@example.com", ["subject"] = "S", ["body"] = "B" }, "ann@example.com");

        // Assert
        Assert.False(stranger.IsAllowed);
        Assert.False(copy.IsAllowed);
        Assert.True(customer.IsAllowed);
        Assert.Equal("ann@example.com", Assert.IsType<AIConversationRecipient>(customer.Record).Address);
        Assert.False(noEmailChannel.IsAllowed);
    }

    [Fact]
    public void SendNotification_NeedsItsOwnPermission()
    {
        AIToolAccessTestServices.AssertNeeds(CommunicationToolPermissions.SendNotifications, SendNotificationTool.TheName);
    }

    [Fact]
    public async Task SendSmsMessage_WithoutPermission_TextsTheCustomerNumber_AsTheConversationHasIt()
    {
        // Arrange
        var sent = new List<SmsMessage>();
        var sms = new Mock<ISmsService>();
        sms.Setup(service => service.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<CancellationToken>()))
            .Callback((SmsMessage message, CancellationToken _) => sent.Add(message))
            .ReturnsAsync(Result.Success());
        var validator = new Mock<IPhoneFormatValidator>();
        validator.Setup(item => item.IsValid(It.IsAny<string>())).Returns(true);

        var serviceCollection = AgentToolTestContext.CreateServices(authorize: (_, _) => false);
        serviceCollection.AddLogging();
        serviceCollection.AddSingleton(sms.Object);
        serviceCollection.AddSingleton(validator.Object);
        serviceCollection.AddCoreAITool<SendSmsTool>(SendSmsTool.TheName).AsExternal().RequirePolicy<SendSmsToolPolicy>();

        await using var services = serviceCollection.BuildServiceProvider();
        var tool = Assert.IsAssignableFrom<AIFunction>(services.GetRequiredKeyedService<AITool>(SendSmsTool.TheName));

        // Act
        using (AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Sms, CustomerAddress = Customer }))
        {
            await tool.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object> { ["phone"] = "1 702 555 0100", ["body"] = "Your link" }) { Services = services }, TestContext.Current.CancellationToken);
        }

        // Assert
        var message = Assert.Single(sent);
        Assert.Equal(Customer, message.To);
    }

    private static async Task<AIToolAccessDecision> DecideInConversationAsync(string toolName, IServiceProvider services, string channel, Dictionary<string, object> arguments, string customerAddress = Customer)
    {
        using var scope = AIConversationScope.Begin(new AIConversationContext { Channel = channel, CustomerAddress = customerAddress });

        return await AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
    }
}
