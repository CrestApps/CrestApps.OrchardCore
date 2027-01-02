using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Agent.Communications;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.AI.Agents;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore;
using OrchardCore.Email;
using OrchardCore.Infrastructure;
using OrchardCore.Sms;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Agent.Communications;

/// <summary>
/// The tools that send a message are not open relays: a caller without their permission, a visitor on a phone call, a
/// text or an e-mail conversation included, sends only to the customer of the conversation, read from the conversation.
/// </summary>
public sealed class SendToolAccessTests
{
    private const string Customer = "+17025550100";

    [Fact]
    public async Task SendSmsMessage_VisitorOnATextConversation_TextsOnlyTheirOwnNumber()
    {
        // Arrange: a texter, who is not signed in.
        var sms = new SentMessages();
        await using var services = CreateServices(signedIn: false, grant: null, sms);

        // Act
        var own = await SendSmsAsync(services, AIConversationChannels.Sms, new() { ["phone"] = "+1 (702) 555-0100", ["body"] = "Your link" });
        var unnamed = await SendSmsAsync(services, AIConversationChannels.Phone, new() { ["body"] = "Your link" });
        var stranger = await SendSmsAsync(services, AIConversationChannels.Sms, new() { ["phone"] = "+15550001111", ["body"] = "Hi" });

        // Assert
        Assert.Equal("The SMS message was sent successfully.", own);
        Assert.Equal("The SMS message was sent successfully.", unnamed);
        Assert.Equal(ConversationRecipientRule.Refusal, stranger);
        Assert.Equal([Customer, Customer], sms.Texts.Select(message => message.To));
    }

    [Fact]
    public async Task SendSmsMessage_VisitorTheChannelPublished_GetsNoPermissionFromTheStaffRequestThatStartedTheTurn()
    {
        // Arrange: staff who may text anyone make the request; the SMS channel publishes the customer as a visitor.
        var sent = new SentMessages();
        var collection = AgentToolTestContext.CreateServices(signedIn: true);
        AddSenders(collection, sent);
        collection.AddSingleton(TestSecurity.Granting(CommunicationToolPermissions.SendSms));
        await using var services = collection.BuildServiceProvider();
        services.GetRequiredService<IUserAccessor>().User = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        var stranger = await SendSmsAsync(services, AIConversationChannels.Sms, new() { ["phone"] = "+15550001111", ["body"] = "Hi" });

        // Assert
        Assert.Equal(ConversationRecipientRule.Refusal, stranger);
        Assert.Empty(sent.Texts);
    }

    [Fact]
    public async Task SendSmsMessage_VisitorInAWebChat_IsRefused()
    {
        // Arrange
        var sms = new SentMessages();
        await using var services = CreateServices(signedIn: false, grant: null, sms);

        // Act
        var chat = await SendSmsAsync(services, AIConversationChannels.Chat, new() { ["phone"] = Customer, ["body"] = "Hi" });
        var outside = await AgentToolTestContext.InvokeAsync(new SendSmsTool(), services, new() { ["phone"] = Customer, ["body"] = "Hi" });

        // Assert
        Assert.Equal(ConversationRecipientRule.Refusal, chat);
        Assert.Equal(ConversationRecipientRule.Refusal, outside);
        Assert.Empty(sms.Texts);
    }

    [Fact]
    public async Task SendSmsMessage_SignedInWithoutPermission_TextsOnlyTheCustomerOfTheConversation()
    {
        // Arrange
        var sms = new SentMessages();
        await using var services = CreateServices(signedIn: true, grant: null, sms);

        // Act
        var stranger = await SendSmsAsync(services, AIConversationChannels.Sms, new() { ["phone"] = "+15550001111", ["body"] = "Hi" });
        var customer = await SendSmsAsync(services, AIConversationChannels.Sms, new() { ["phone"] = "1 702 555 0100", ["body"] = "Hi" });

        // Assert
        Assert.Equal(ConversationRecipientRule.Refusal, stranger);
        Assert.Equal("The SMS message was sent successfully.", customer);
        Assert.Equal(Customer, Assert.Single(sms.Texts).To);
    }

    [Fact]
    public async Task SendSmsMessage_WithPermission_TextsAnyNumber()
    {
        // Arrange
        var sms = new SentMessages();
        await using var services = CreateServices(signedIn: true, grant: "SendSmsWithAITools", sms);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SendSmsTool(), services, new() { ["phone"] = "+15550001111", ["body"] = "Hi" });

        // Assert
        Assert.Equal("The SMS message was sent successfully.", result);
        Assert.Equal("+15550001111", Assert.Single(sms.Texts).To);
    }

    [Theory]
    [InlineData(SendSmsTool.TheName, true, "+15550001111", "Text +15550001111. It can't be taken back.")]
    [InlineData(SendSmsTool.TheName, false, "+15550001111", "This will be refused: this conversation may not text that number.")]
    [InlineData(SendSmsTool.TheName, false, null, "Text +17025550100. It can't be taken back.")]
    [InlineData(SendEmailTool.TheName, true, "bo@example.com", "E-mail bo@example.com, with a copy to ann@example.com, with the subject 'Hello'. It can't be taken back.")]
    public async Task TheApprovalCard_SaysWhoReallyGetsTheMessage(string tool, bool permitted, string to, string expected)
    {
        // Arrange
        var collection = AgentToolTestContext.CreateServices(signedIn: true, (_, _) => permitted);
        AddSenders(collection, new SentMessages());
        collection.AddSingleton(new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null).Object);
        await using var services = collection.BuildServiceProvider();
        using var conversation = AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Sms, CustomerAddress = Customer });
        var arguments = new Dictionary<string, object> { ["subject"] = "Hello", ["cc"] = "ann@example.com" };

        if (to is not null)
        {
            arguments["phone"] = to;
            arguments["to"] = to;
        }

        // Act
        var said = await AgentToolTestContext.InvokeAsync(new ToolCallSentence<CommunicationCallDescriber>(tool), services, arguments);

        // Assert
        Assert.Equal(expected, said);
    }

    [Fact]
    public async Task SendEmail_VisitorInAnEmailConversation_WritesOnlyToTheCustomer_AndSendsNoCopies()
    {
        // Arrange
        var sent = new SentMessages();
        await using var services = CreateServices(signedIn: false, grant: null, sent);

        // Act
        var stranger = await SendEmailAsync(services, AIConversationChannels.Email, new() { ["to"] = "someone@example.com", ["subject"] = "S", ["body"] = "B" });
        var copy = await SendEmailAsync(services, AIConversationChannels.Email, new() { ["to"] = "ANN@example.com", ["bcc"] = "someone@example.com", ["subject"] = "S", ["body"] = "B" });
        var customer = await SendEmailAsync(services, AIConversationChannels.Email, new() { ["to"] = "ANN@example.com", ["subject"] = "S", ["body"] = "B" });
        var noEmailChannel = await SendEmailAsync(services, AIConversationChannels.Sms, new() { ["to"] = "ann@example.com", ["subject"] = "S", ["body"] = "B" });

        // Assert
        Assert.Equal(ConversationRecipientRule.Refusal, stranger);
        Assert.Equal(ConversationRecipientRule.Refusal, copy);
        Assert.Equal("The email was sent successfully.", customer);
        Assert.Equal(ConversationRecipientRule.Refusal, noEmailChannel);

        var mail = Assert.Single(sent.Mails);
        Assert.Equal("ann@example.com", mail.To);
        Assert.Null(mail.Bcc);
    }

    [Fact]
    public async Task SendEmail_WithPermission_WritesToAnyAddress()
    {
        // Arrange
        var sent = new SentMessages();
        await using var services = CreateServices(signedIn: true, grant: "SendEmailWithAITools", sent);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SendEmailTool(), services, new() { ["to"] = "someone@example.com", ["cc"] = "other@example.com", ["subject"] = "S", ["body"] = "B" });

        // Assert
        Assert.Equal("The email was sent successfully.", result);
        Assert.Equal("other@example.com", Assert.Single(sent.Mails).Cc);
    }

    [Fact]
    public void SendSms_LetsAnyoneCall_AndChecksTheRecipientItself_AndSendEmailHasAPolicy()
    {
        // The customer of a phone call or a text conversation is not signed in, so anyone may call the SMS tool.
        var tools = AIAgentRosterTests.RegisteredTools.Tools;

        Assert.True(tools[SendSmsTool.TheName].AccessRule.IsAnonymousSafe);
        Assert.False(tools[SendEmailTool.TheName].AccessRule.IsAnonymousSafe);
        Assert.Equal(typeof(SendEmailPolicy), tools[SendEmailTool.TheName].AccessRule.PolicyType);
        Assert.True(tools[SendSmsTool.TheName].RequiresApproval);
        Assert.True(tools[SendEmailTool.TheName].RequiresApproval);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("SendEmailWithAITools", true)]
    public async Task SendEmail_ToSomeoneTheCallerMayNotWriteTo_IsRefusedBeforeAnyoneIsAskedToApproveIt(string grant, bool expected)
    {
        // Arrange
        await using var services = CreateServices(signedIn: true, grant, new SentMessages());
        AIAgentRosterTests.RegisteredTools.TryGetTool(SendEmailTool.TheName, out var tool);
        var gate = new DefaultAIToolAccessGate(services, NullLogger<DefaultAIToolAccessGate>.Instance);

        // Act: a call that needs an approval is checked with its rule before a person is asked.
        var decision = await AIToolAccessTestServices.DecideAsync(SendEmailTool.TheName, services, new() { ["to"] = "someone@example.com", ["subject"] = "S", ["body"] = "B" });
        var offered = await gate.CanOfferAsync(AIToolAccessSubject.ForDefinition(tool), AIToolCaller.From(services.GetRequiredService<IUserAccessor>()), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
        Assert.Equal(expected ? null : ConversationRecipientRule.Refusal, decision.Reason);
        Assert.Equal(expected, offered);
    }

    [Fact]
    public async Task SendEmail_InAnEmailConversation_LetsAVisitorWriteToTheCustomerOnly()
    {
        // Arrange
        await using var services = CreateServices(signedIn: false, grant: null, new SentMessages());
        using var conversation = AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Email, CustomerAddress = "ann@example.com" });

        // Act
        var customer = await AIToolAccessTestServices.DecideAsync(SendEmailTool.TheName, services, new() { ["to"] = "ann@example.com" });
        var stranger = await AIToolAccessTestServices.DecideAsync(SendEmailTool.TheName, services, new() { ["to"] = "someone@example.com" });

        // Assert
        Assert.True(customer.IsAllowed);
        Assert.False(stranger.IsAllowed);
    }

    [Fact]
    public void SendNotification_NeedsItsOwnPermission()
    {
        AIToolAccessTestServices.AssertNeeds(CommunicationToolPermissions.SendNotifications, SendNotificationTool.TheName);
    }

    private static ServiceProvider CreateServices(bool signedIn, string grant, SentMessages sent)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, (permission, _) => permission.Name == grant);

        AddSenders(services, sent);

        return services.BuildServiceProvider();
    }

    private static void AddSenders(IServiceCollection services, SentMessages sent)
    {
        var sms = new Mock<ISmsService>();
        sms.Setup(service => service.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<CancellationToken>()))
            .Callback((SmsMessage message, CancellationToken _) => sent.Texts.Add(message))
            .ReturnsAsync(Result.Success());

        var email = new Mock<IEmailService>();
        email.Setup(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((MailMessage message, string _, CancellationToken _) => sent.Mails.Add(message))
            .ReturnsAsync(Result.Success());

        var validator = new Mock<IPhoneFormatValidator>();
        validator.Setup(item => item.IsValid(It.IsAny<string>())).Returns(true);

        services.AddLogging();
        services.AddSingleton(sms.Object);
        services.AddSingleton(email.Object);
        services.AddSingleton(validator.Object);
    }

    private static async Task<string> SendSmsAsync(IServiceProvider services, string channel, Dictionary<string, object> arguments)
    {
        using var conversation = AIConversationScope.Begin(new AIConversationContext { Channel = channel, CustomerAddress = Customer });

        return await AgentToolTestContext.InvokeAsync(new SendSmsTool(), services, arguments);
    }

    private static async Task<string> SendEmailAsync(IServiceProvider services, string channel, Dictionary<string, object> arguments)
    {
        using var conversation = AIConversationScope.Begin(new AIConversationContext { Channel = channel, CustomerAddress = "ann@example.com" });

        return await AgentToolTestContext.InvokeAsync(new SendEmailTool(), services, arguments);
    }

    private sealed class SentMessages
    {
        public List<SmsMessage> Texts { get; } = [];

        public List<MailMessage> Mails { get; } = [];
    }
}
